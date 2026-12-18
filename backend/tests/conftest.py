import os
from collections.abc import Generator

import pytest
from fastapi import HTTPException, status
from fastapi.testclient import TestClient
from sqlalchemy import create_engine, event
from sqlalchemy.orm import Session, sessionmaker

# Ensure Settings loads cleanly with test values before importing app modules.
TEST_SERVER_API_KEY = "test-dedicated-server-key-do-not-use-in-prod"
os.environ.setdefault("DATABASE_URL", "sqlite:///./test_photon.db")
os.environ["DEDICATED_SERVER_API_KEY"] = TEST_SERVER_API_KEY

from app.core.config import Settings, get_settings  # noqa: E402
from app.core.security import VerifiedFirebaseIdentity, get_firebase_verifier  # noqa: E402
from app.db.base import Base  # noqa: E402
from app.db.session import get_db  # noqa: E402
from app.main import create_app  # noqa: E402
from app.services.seed import seed_defaults  # noqa: E402


class FakeFirebaseVerifier:
    """Test double simulating server-side Firebase ID token verification."""

    def __init__(self, valid_tokens: dict[str, VerifiedFirebaseIdentity]) -> None:
        self._tokens = valid_tokens

    def verify_id_token(self, id_token: str) -> VerifiedFirebaseIdentity:
        identity = self._tokens.get(id_token)
        if identity is None:
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or expired Firebase ID token.",
                headers={"WWW-Authenticate": "Bearer"},
            )
        return identity


@pytest.fixture()
def test_tokens() -> dict[str, VerifiedFirebaseIdentity]:
    return {
        "tok_alice": VerifiedFirebaseIdentity("fb_uid_alice", "alice@example.com", True),
        "tok_bob": VerifiedFirebaseIdentity("fb_uid_bob", "bob@example.com", True),
        "tok_charlie": VerifiedFirebaseIdentity("fb_uid_charlie", "charlie@example.com", True),
    }


@pytest.fixture()
def client(tmp_path, test_tokens) -> Generator[TestClient, None, None]:
    db_file = tmp_path / "photon_test.db"
    db_url = f"sqlite:///{db_file.as_posix()}"

    test_engine = create_engine(db_url, connect_args={"check_same_thread": False})

    @event.listens_for(test_engine, "connect")
    def _enable_fk(dbapi_conn, _conn_rec):
        cursor = dbapi_conn.cursor()
        cursor.execute("PRAGMA foreign_keys=ON")
        cursor.close()

    Base.metadata.create_all(bind=test_engine)
    TestingSessionLocal = sessionmaker(bind=test_engine, autoflush=False, autocommit=False, expire_on_commit=False)

    seed_db = TestingSessionLocal()
    try:
        seed_defaults(seed_db)
    finally:
        seed_db.close()

    get_settings.cache_clear()
    test_settings = Settings(
        app_env="testing",
        database_url=db_url,
        dedicated_server_api_key=TEST_SERVER_API_KEY,
        rate_limit_requests_per_window=200,
        rate_limit_window_seconds=60,
    )

    app = create_app(run_seed_on_startup=False)

    def _override_db() -> Generator[Session, None, None]:
        db = TestingSessionLocal()
        try:
            yield db
        finally:
            db.close()

    app.dependency_overrides[get_db] = _override_db
    app.dependency_overrides[get_settings] = lambda: test_settings
    app.dependency_overrides[get_firebase_verifier] = lambda: FakeFirebaseVerifier(test_tokens)
    app.state.test_session_maker = TestingSessionLocal

    with TestClient(app) as test_client:
        yield test_client

    test_engine.dispose()
    get_settings.cache_clear()


def auth_headers(token: str) -> dict[str, str]:
    return {"Authorization": f"Bearer {token}"}


def server_headers(key: str = TEST_SERVER_API_KEY) -> dict[str, str]:
    return {"X-Server-API-Key": key}
