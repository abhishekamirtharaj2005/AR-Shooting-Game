from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.core.security import get_current_user
from app.db.models import User, Weapon
from app.db.session import get_db
from app.schemas.api_schemas import WeaponResponse

router = APIRouter(prefix="/weapons", tags=["weapons"])


@router.get("", response_model=list[WeaponResponse])
def list_weapons(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[Weapon]:
    _ = current_user
    return list(
        db.scalars(
            select(Weapon).where(Weapon.is_active.is_(True)).order_by(Weapon.display_name.asc())
        ).all()
    )


@router.get("/{weapon_code}", response_model=WeaponResponse)
def get_weapon(
    weapon_code: str,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> Weapon:
    _ = current_user
    weapon = db.scalar(select(Weapon).where(Weapon.weapon_code == weapon_code.strip()))
    if weapon is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Weapon configuration not found.")
    return weapon
