from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.core.security import get_current_user
from app.core.username import validate_username
from app.db.models import PlayerProfile, User, Weapon
from app.db.session import get_db
from app.schemas.api_schemas import (
    LockedWeaponInfo,
    PlayerProfileResponse,
    PlayerProgressionResponse,
    ProfileUpdateRequest,
)
from app.services.progression import compute_level_for_xp, xp_required_for_level

router = APIRouter(prefix="/profiles", tags=["profiles"])


@router.get("/me", response_model=PlayerProfileResponse)
def get_my_profile(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> PlayerProfile:
    profile = db.scalar(select(PlayerProfile).where(PlayerProfile.user_id == current_user.id))
    if profile is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Player profile not found.")
    return profile


@router.patch("/me", response_model=PlayerProfileResponse)
def update_my_profile(
    payload: ProfileUpdateRequest,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> PlayerProfile:
    profile = db.scalar(select(PlayerProfile).where(PlayerProfile.user_id == current_user.id))
    if profile is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Player profile not found.")

    if payload.username is not None:
        display_username, normalized = validate_username(payload.username)
        conflict = db.scalar(
            select(PlayerProfile).where(
                PlayerProfile.username_normalized == normalized,
                PlayerProfile.user_id != current_user.id,
            )
        )
        if conflict is not None:
            raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Username is already taken.")
        profile.username = display_username
        profile.username_normalized = normalized

    if payload.display_name is not None:
        profile.display_name = payload.display_name

    if payload.avatar_url is not None:
        profile.avatar_url = payload.avatar_url

    db.commit()
    db.refresh(profile)
    return profile


@router.get("/me/progression", response_model=PlayerProgressionResponse)
def get_my_progression(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> PlayerProgressionResponse:
    profile = db.scalar(select(PlayerProfile).where(PlayerProfile.user_id == current_user.id))
    if profile is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Player profile not found.")

    level = compute_level_for_xp(profile.xp)
    next_xp = xp_required_for_level(level + 1)

    weapons = list(db.scalars(select(Weapon).where(Weapon.is_active.is_(True)).order_by(Weapon.unlock_level.asc())).all())
    unlocked = [w.weapon_code for w in weapons if level >= w.unlock_level]
    locked = [
        LockedWeaponInfo(weapon_code=w.weapon_code, display_name=w.display_name, required_level=w.unlock_level)
        for w in weapons
        if level < w.unlock_level
    ]

    return PlayerProgressionResponse(
        user_id=profile.user_id,
        username=profile.username,
        xp=profile.xp,
        level=level,
        next_level_xp=next_xp,
        total_matches=profile.total_matches,
        total_wins=profile.total_wins,
        total_kills=profile.total_kills,
        total_deaths=profile.total_deaths,
        unlocked_weapon_codes=unlocked,
        locked_weapons=locked,
    )


@router.get("/{username}", response_model=PlayerProfileResponse)
def get_profile_by_username(
    username: str,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> PlayerProfile:
    _ = current_user
    profile = db.scalar(
        select(PlayerProfile).where(PlayerProfile.username_normalized == username.strip().lower())
    )
    if profile is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Player profile not found.")
    return profile
