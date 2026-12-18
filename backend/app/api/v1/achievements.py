from fastapi import APIRouter, Depends
from sqlalchemy import select
from sqlalchemy.orm import Session, joinedload

from app.core.security import get_current_user
from app.db.models import Achievement, PlayerAchievement, User
from app.db.session import get_db
from app.schemas.api_schemas import AchievementResponse, PlayerAchievementResponse

router = APIRouter(prefix="/achievements", tags=["achievements"])


@router.get("", response_model=list[AchievementResponse])
def list_achievements(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[Achievement]:
    _ = current_user
    return list(db.scalars(select(Achievement).order_by(Achievement.code.asc())).all())


@router.get("/me", response_model=list[PlayerAchievementResponse])
def get_my_achievements(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[PlayerAchievementResponse]:
    rows = list(
        db.scalars(
            select(PlayerAchievement)
            .options(joinedload(PlayerAchievement.achievement))
            .where(PlayerAchievement.user_id == current_user.id)
            .order_by(PlayerAchievement.unlocked_at.desc())
        ).all()
    )
    return [
        PlayerAchievementResponse(
            achievement=AchievementResponse.model_validate(r.achievement),
            unlocked_at=r.unlocked_at,
        )
        for r in rows
    ]
