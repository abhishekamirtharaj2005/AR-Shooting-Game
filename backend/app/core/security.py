import hmac
import logging
from dataclasses import dataclass
from typing import Protocol

from fastapi import Depends, Header, HTTPException, status
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.core.config import Settings, get_settings
from app.db.models import User
from app.db.session import get_db

logger = logging.getLogger(__name__)


@dataclass(frozen=True)
class VerifiedFirebaseIdentity:
    """Identity extracted strictly from a server-verified Firebase ID token."""

    firebase_uid: str
    email: str | None = None
    email_verified: bool = False


class FirebaseTokenVerifier(Protocol):
    def verify_id_token(self, id_token: str) -> VerifiedFirebaseIdentity:
        ...


class FirebaseAdminTokenVerifier:
    """Verifies Firebase ID tokens server-side using firebase-admin SDK. Fails closed if unconfigured."""

    def __init__(self, settings: Settings) -> None:
        self._settings = settings
        self._initialized = False
        self._init_error: str | None = None

    def _ensure_initialized(self) -> None:
        if self._initialized:
            return
        if self._init_error is not None:
            raise HTTPException(
                status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
                detail="Firebase authentication is not configured on this server.",
            )

        try:
            import firebase_admin
            from firebase_admin import credentials

            if not firebase_admin._apps:
                if self._settings.firebase_credentials_path:
                    cred = credentials.Certificate(self._settings.firebase_credentials_path)
                    options = (
                        {"projectId": self._settings.firebase_project_id}
                        if self._settings.firebase_project_id
                        else None
                    )
                    firebase_admin.initialize_app(cred, options=options)
                else:
                    raise RuntimeError("FIREBASE_CREDENTIALS_PATH is not configured.")
            self._initialized = True
        except Exception as exc:
            self._init_error = str(exc)
            logger.error("Firebase Admin SDK initialization failed", extra={"reason": type(exc).__name__})
            raise HTTPException(
                status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
                detail="Firebase authentication is not configured on this server.",
            ) from exc

    def verify_id_token(self, id_token: str) -> VerifiedFirebaseIdentity:
        self._ensure_initialized()
        from firebase_admin import auth as firebase_auth

        try:
            decoded = firebase_auth.verify_id_token(id_token, check_revoked=True)
        except Exception as exc:
            logger.warning("Firebase ID token verification rejected", extra={"reason": type(exc).__name__})
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or expired Firebase ID token.",
                headers={"WWW-Authenticate": "Bearer"},
            ) from exc

        uid = decoded.get("uid")
        if not uid or not isinstance(uid, str):
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Verified token did not include a valid uid.",
                headers={"WWW-Authenticate": "Bearer"},
            )

        return VerifiedFirebaseIdentity(
            firebase_uid=uid,
            email=decoded.get("email"),
            email_verified=bool(decoded.get("email_verified", False)),
        )


def get_firebase_verifier(settings: Settings = Depends(get_settings)) -> FirebaseTokenVerifier:
    return FirebaseAdminTokenVerifier(settings)


def extract_bearer_token(authorization: str | None) -> str:
    if not authorization:
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Missing Authorization Bearer token.",
            headers={"WWW-Authenticate": "Bearer"},
        )

    parts = authorization.split(" ", 1)
    if len(parts) != 2 or parts[0].lower() != "bearer" or not parts[1].strip():
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Malformed Authorization header. Expected 'Bearer <token>'.",
            headers={"WWW-Authenticate": "Bearer"},
        )

    return parts[1].strip()


def get_verified_identity(
    authorization: str | None = Header(default=None),
    verifier: FirebaseTokenVerifier = Depends(get_firebase_verifier),
) -> VerifiedFirebaseIdentity:
    token = extract_bearer_token(authorization)
    return verifier.verify_id_token(token)


def get_current_user(
    identity: VerifiedFirebaseIdentity = Depends(get_verified_identity),
    db: Session = Depends(get_db),
) -> User:
    user = db.scalar(select(User).where(User.firebase_uid == identity.firebase_uid))
    if user is None:
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="User is not registered. Call /api/v1/auth/register first.",
        )
    if not user.is_active:
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="User account is disabled.",
        )
    return user


def require_dedicated_server(
    x_server_api_key: str | None = Header(default=None, alias="X-Server-API-Key"),
    settings: Settings = Depends(get_settings),
) -> None:
    """Restricts authoritative match events/finalization strictly to dedicated Unity game servers."""
    expected = settings.dedicated_server_api_key
    if not expected:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Dedicated server ingestion key is not configured.",
        )

    if not x_server_api_key or not hmac.compare_digest(x_server_api_key, expected):
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="Invalid dedicated server credentials.",
        )


def require_admin_user(current_user: User = Depends(get_current_user)) -> User:
    """Restricts security audit inspection and human review strictly to admin accounts."""
    if not current_user.is_admin:
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="Administrator privileges required.",
        )
    return current_user
