from fastapi import APIRouter, Depends, Query
from sqlalchemy import desc, select
from sqlalchemy.orm import Session

from app.core.security import get_current_user
from app.db.models import PlayerProfile, User
from app.db.session import get_db
from app.schemas.api_schemas import LeaderboardEntryResponse

router = APIRouter(prefix="/leaderboards", tags=["leaderboards"])


@router.get("", response_model=list[LeaderboardEntryResponse])
def get_leaderboard(
    limit: int = Query(default=25, ge=1, le=100),
    offset: int = Query(default=0, ge=0),
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[LeaderboardEntryResponse]:
    _ = current_user
    profiles = list(
        db.scalars(
            select(PlayerProfile)
            .order_by(
                desc(PlayerProfile.total_wins),
                desc(PlayerProfile.total_kills),
                desc(PlayerProfile.xp),
                PlayerProfile.username_normalized.asc(),
            )
            .limit(limit)
            .offset(offset)
        ).all()
    )

    return [
        LeaderboardEntryResponse(
            rank=offset + idx + 1,
            user_id=p.user_id,
            username=p.username,
            display_name=p.display_name,
            total_wins=p.total_wins,
            total_kills=p.total_kills,
            total_deaths=p.total_deaths,
            total_matches=p.total_matches,
            xp=p.xp,
            level=p.level,
        )
        for idx, p in enumerate(profiles)
    ]
