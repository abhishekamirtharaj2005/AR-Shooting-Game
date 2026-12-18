import logging
import time
import uuid
from contextlib import asynccontextmanager

from fastapi import FastAPI, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse

from app.api.v1.router import api_v1_router
from app.core.config import get_settings
from app.core.logging_config import configure_logging
from app.core.rate_limit import RateLimitMiddleware, SlidingWindowRateLimiter
from app.db.session import SessionLocal
from app.services.seed import seed_defaults

logger = logging.getLogger(__name__)


def create_app(run_seed_on_startup: bool = True) -> FastAPI:
    settings = get_settings()
    configure_logging(settings.log_level)

    @asynccontextmanager
    async def lifespan(_app: FastAPI):
        if run_seed_on_startup:
            db = SessionLocal()
            try:
                seed_defaults(db)
            except Exception as exc:
                logger.warning("Startup seed skipped", extra={"reason": type(exc).__name__})
            finally:
                db.close()
        yield

    docs_url = "/docs" if settings.enable_docs else None
    redoc_url = "/redoc" if settings.enable_docs else None
    openapi_url = f"{settings.api_v1_prefix}/openapi.json" if settings.enable_docs else None

    app = FastAPI(
        title=settings.app_name,
        version="1.0.0",
        docs_url=docs_url,
        redoc_url=redoc_url,
        openapi_url=openapi_url,
        lifespan=lifespan,
    )

    app.add_middleware(
        CORSMiddleware,
        allow_origins=settings.cors_origins_list,
        allow_credentials=True,
        allow_methods=["GET", "POST", "PATCH", "DELETE", "OPTIONS"],
        allow_headers=["Authorization", "Content-Type", "X-Request-ID", "X-Server-API-Key"],
    )

    limiter = SlidingWindowRateLimiter(
        max_requests=settings.rate_limit_requests_per_window,
        window_seconds=settings.rate_limit_window_seconds,
    )
    app.add_middleware(
        RateLimitMiddleware,
        limiter=limiter,
        exempt_paths={f"{settings.api_v1_prefix}/health"},
    )

    @app.middleware("http")
    async def structured_request_logging(request: Request, call_next):
        request_id = request.headers.get("X-Request-ID") or uuid.uuid4().hex
        start = time.perf_counter()
        response = await call_next(request)
        duration_ms = round((time.perf_counter() - start) * 1000.0, 2)
        response.headers["X-Request-ID"] = request_id
        logger.info(
            "http_request",
            extra={
                "request_id": request_id,
                "method": request.method,
                "path": request.url.path,
                "status_code": response.status_code,
                "duration_ms": duration_ms,
            },
        )
        return response

    @app.exception_handler(Exception)
    async def unhandled_exception_handler(_request: Request, exc: Exception):
        logger.error("unhandled_exception", extra={"exception_type": type(exc).__name__})
        return JSONResponse(status_code=500, content={"detail": "Internal server error."})

    app.include_router(api_v1_router, prefix=settings.api_v1_prefix)
    return app


app = create_app()
