from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy import select
from sqlalchemy.exc import IntegrityError
from sqlalchemy.orm import Session, joinedload

from app.core.security import VerifiedFirebaseIdentity, get_current_user, get_verified_identity
from app.core.username import validate_username
from app.db.base import utc_now
from app.db.models import PlayerProfile, User
from app.db.session import get_db
from app.schemas.api_schemas import RegisterRequest, UserResponse

router = APIRouter(prefix="/auth", tags=["auth"])


@router.post("/register", response_model=UserResponse, status_code=status.HTTP_201_CREATED)
def register_user(
    payload: RegisterRequest,
    identity: VerifiedFirebaseIdentity = Depends(get_verified_identity),
    db: Session = Depends(get_db),
) -> User:
    """Registers a Firebase-authenticated user and creates their initial player profile."""
    existing_user = db.scalar(select(User).where(User.firebase_uid == identity.firebase_uid))
    if existing_user is not None:
        raise HTTPException(
            status_code=status.HTTP_409_CONFLICT,
            detail="User is already registered.",
        )

    display_username, normalized = validate_username(payload.username)
    taken = db.scalar(select(PlayerProfile).where(PlayerProfile.username_normalized == normalized))
    if taken is not None:
        raise HTTPException(
            status_code=status.HTTP_409_CONFLICT,
            detail="Username is already taken.",
        )

    now = utc_now()
    user = User(
        firebase_uid=identity.firebase_uid,
        email=identity.email,
        last_login_at=now,
    )
    profile = PlayerProfile(
        user=user,
        username=display_username,
        username_normalized=normalized,
        display_name=payload.display_name or display_username,
        avatar_url=payload.avatar_url,
    )
    db.add(user)
    db.add(profile)
    try:
        db.commit()
    except IntegrityError as exc:
        db.rollback()
        raise HTTPException(
            status_code=status.HTTP_409_CONFLICT,
            detail="User or username already exists.",
        ) from exc

    return db.scalar(
        select(User).options(joinedload(User.profile)).where(User.id == user.id)
    )


@router.post("/login", response_model=UserResponse)
def login_user(
    identity: VerifiedFirebaseIdentity = Depends(get_verified_identity),
    db: Session = Depends(get_db),
) -> User:
    """Verifies Firebase ID token and records login timestamp for a registered user."""
    user = db.scalar(
        select(User)
        .options(joinedload(User.profile))
        .where(User.firebase_uid == identity.firebase_uid)
    )
    if user is None:
        raise HTTPException(
            status_code=status.HTTP_404_NOT_FOUND,
            detail="Account not registered. Call /api/v1/auth/register first.",
        )
    if not user.is_active:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Account disabled.")

    user.last_login_at = utc_now()
    if identity.email and not user.email:
        user.email = identity.email
    db.commit()
    db.refresh(user)
    return user


@router.get("/me", response_model=UserResponse)
def get_me(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> User:
    return db.scalar(
        select(User).options(joinedload(User.profile)).where(User.id == current_user.id)
    )
