import hmac
import secrets
import uuid

from fastapi import APIRouter, Depends, HTTPException, Query, status
from sqlalchemy import select
from sqlalchemy.exc import IntegrityError
from sqlalchemy.orm import Session, selectinload

from app.core.security import get_current_user, require_dedicated_server
from app.db.base import utc_now
from app.db.models import (
    Achievement,
    Arena,
    Match,
    MatchEvent,
    MatchParticipant,
    PlayerAchievement,
    PlayerProfile,
    SecurityEvent,
    User,
)
from app.db.session import get_db
from app.services.progression import compute_level_for_xp, compute_match_xp_reward
from app.schemas.api_schemas import (
    MatchCreateRequest,
    MatchEventIngestRequest,
    MatchEventResponse,
    MatchFinalizeRequest,
    MatchParticipantResponse,
    MatchResponse,
    ParticipantJoinRequest,
)

router = APIRouter(prefix="/matches", tags=["matches"])

_ROOM_ALPHABET = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"


def _generate_room_code(length: int = 6) -> str:
    return "".join(secrets.choice(_ROOM_ALPHABET) for _ in range(length))


def _load_match(db: Session, match_id: uuid.UUID) -> Match | None:
    return db.scalar(
        select(Match)
        .options(selectinload(Match.participants))
        .where(Match.id == match_id)
    )


def _assert_match_access(match: Match, user: User) -> None:
    if user.is_admin or match.created_by_user_id == user.id:
        return
    if any(p.user_id == user.id for p in match.participants):
        return
    raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Access denied to this match.")


def _unlock_achievement_if_missing(db: Session, user_id: uuid.UUID, code: str) -> int:
    achievement = db.scalar(select(Achievement).where(Achievement.code == code))
    if achievement is None:
        return 0
    existing = db.scalar(
        select(PlayerAchievement).where(
            PlayerAchievement.user_id == user_id,
            PlayerAchievement.achievement_id == achievement.id,
        )
    )
    if existing is not None:
        return 0
    db.add(PlayerAchievement(user_id=user_id, achievement_id=achievement.id))
    return achievement.xp_reward


@router.get("/history/me", response_model=list[MatchResponse])
def get_my_match_history(
    limit: int = Query(default=20, ge=1, le=100),
    offset: int = Query(default=0, ge=0),
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[Match]:
    stmt = (
        select(Match)
        .join(MatchParticipant, MatchParticipant.match_id == Match.id)
        .options(selectinload(Match.participants))
        .where(MatchParticipant.user_id == current_user.id)
        .order_by(Match.created_at.desc())
        .limit(limit)
        .offset(offset)
    )
    return list(db.scalars(stmt).unique().all())


@router.post("", response_model=MatchResponse, status_code=status.HTTP_201_CREATED)
def create_match(
    payload: MatchCreateRequest,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> Match:
    arena = db.scalar(select(Arena).where(Arena.id == payload.arena_id, Arena.is_active.is_(True)))
    if arena is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Arena not found.")
    if not arena.is_public and arena.owner_user_id != current_user.id and not current_user.is_admin:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Cannot host match in a private arena you do not own.")

    room_code = payload.room_code.upper() if payload.room_code else _generate_room_code()
    if db.scalar(select(Match).where(Match.room_code == room_code)) is not None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Room code already in use.")

    match = Match(
        room_code=room_code,
        arena_id=arena.id,
        created_by_user_id=current_user.id,
        game_mode=payload.game_mode,
        duration_seconds=payload.duration_seconds,
        target_score=payload.target_score,
        environment_mode=payload.environment_mode,
        is_restricted=payload.is_restricted,
        max_players=payload.max_players,
        status="waiting",
    )
    creator_participant = MatchParticipant(match=match, user_id=current_user.id, team="alpha")
    db.add(match)
    db.add(creator_participant)
    try:
        db.commit()
    except IntegrityError as exc:
        db.rollback()
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Match creation conflict.") from exc

    return _load_match(db, match.id)


@router.get("/{match_id}", response_model=MatchResponse)
def get_match(
    match_id: uuid.UUID,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> Match:
    match = _load_match(db, match_id)
    if match is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Match not found.")
    _assert_match_access(match, current_user)
    return match


@router.post("/{match_id}/participants", response_model=MatchParticipantResponse, status_code=status.HTTP_201_CREATED)
def join_match(
    match_id: uuid.UUID,
    payload: ParticipantJoinRequest,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> MatchParticipant:
    match = _load_match(db, match_id)
    if match is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Match not found.")
    if match.status != "waiting":
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Match is no longer accepting new players.")

    existing = next((p for p in match.participants if p.user_id == current_user.id), None)
    if existing is not None:
        return existing

    # Enforce access control for restricted matches or private arenas.
    arena = db.scalar(select(Arena).where(Arena.id == match.arena_id))
    is_privileged = (
        current_user.is_admin
        or match.created_by_user_id == current_user.id
        or (arena is not None and arena.owner_user_id == current_user.id)
    )
    requires_code = match.is_restricted or (arena is not None and not arena.is_public)
    if requires_code and not is_privileged:
        provided = (payload.room_code or "").upper()
        if not provided or not hmac.compare_digest(provided, match.room_code.upper()):
            db.add(
                SecurityEvent(
                    match_id=match.id,
                    user_id=current_user.id,
                    event_type="unauthorized_join_attempt",
                    severity="high",
                    source="backend_api",
                    recommended_action="reject_request",
                    details={"reason": "restricted_match_missing_or_invalid_room_code"},
                )
            )
            db.commit()
            raise HTTPException(
                status_code=status.HTTP_403_FORBIDDEN,
                detail="Valid room code or invite permission is required to join this restricted match.",
            )

    if len(match.participants) >= match.max_players:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Match is full.")

    participant = MatchParticipant(match_id=match.id, user_id=current_user.id, team=payload.team)
    db.add(participant)
    db.commit()
    db.refresh(participant)
    return participant


@router.get("/{match_id}/events", response_model=list[MatchEventResponse])
def list_match_events(
    match_id: uuid.UUID,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[MatchEvent]:
    match = _load_match(db, match_id)
    if match is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Match not found.")
    _assert_match_access(match, current_user)

    return list(
        db.scalars(
            select(MatchEvent).where(MatchEvent.match_id == match.id).order_by(MatchEvent.occurred_at.asc())
        ).all()
    )


@router.post(
    "/{match_id}/events",
    response_model=MatchEventResponse,
    status_code=status.HTTP_201_CREATED,
    dependencies=[Depends(require_dedicated_server)],
)
def ingest_authoritative_match_event(
    match_id: uuid.UUID,
    payload: MatchEventIngestRequest,
    db: Session = Depends(get_db),
) -> MatchEvent:
    """Server-only endpoint for discrete match events (NEVER accepts client tokens or pose telemetry)."""
    match = _load_match(db, match_id)
    if match is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Match not found.")

    if payload.event_type == "match_started" and match.status == "waiting":
        match.status = "active"
        match.started_at = utc_now()

    ev = MatchEvent(
        match_id=match.id,
        event_type=payload.event_type,
        actor_user_id=payload.actor_user_id,
        target_user_id=payload.target_user_id,
        weapon_code=payload.weapon_code,
        event_payload=payload.event_payload,
    )
    db.add(ev)
    db.commit()
    db.refresh(ev)
    return ev


@router.post(
    "/{match_id}/finalize",
    response_model=MatchResponse,
    dependencies=[Depends(require_dedicated_server)],
)
def finalize_match_authoritative(
    match_id: uuid.UUID,
    payload: MatchFinalizeRequest,
    db: Session = Depends(get_db),
) -> Match:
    """Server-only match finalization endpoint. Clients can NEVER submit authoritative match outcomes."""
    match = _load_match(db, match_id)
    if match is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Match not found.")
    if match.status in ("completed", "aborted"):
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Match has already been finalized.")

    match.status = payload.status
    match.ended_at = utc_now()
    match.winner_user_id = payload.winner_user_id

    by_user = {p.user_id: p for p in match.participants}
    for stat in payload.participants:
        participant = by_user.get(stat.user_id)
        if participant is None:
            participant = MatchParticipant(match_id=match.id, user_id=stat.user_id, team=stat.team)
            db.add(participant)

        participant.team = stat.team
        participant.kills = stat.kills
        participant.deaths = stat.deaths
        participant.score = stat.score
        participant.zone_captures = stat.zone_captures
        participant.shots_fired = stat.shots_fired
        participant.shots_hit = min(stat.shots_hit, stat.shots_fired)
        participant.damage_dealt = stat.damage_dealt
        participant.is_winner = stat.is_winner

        if payload.status == "completed":
            profile = db.scalar(select(PlayerProfile).where(PlayerProfile.user_id == stat.user_id))
            if profile is not None:
                profile.total_matches += 1
                profile.total_wins += 1 if stat.is_winner else 0
                profile.total_kills += stat.kills
                profile.total_deaths += stat.deaths
                profile.total_shots_fired += stat.shots_fired
                profile.total_shots_hit += participant.shots_hit
                profile.xp += compute_match_xp_reward(stat.kills, stat.zone_captures, stat.is_winner, completed=True)

                bonus_xp = _unlock_achievement_if_missing(db, stat.user_id, "FIRST_MATCH")
                if stat.kills > 0:
                    bonus_xp += _unlock_achievement_if_missing(db, stat.user_id, "FIRST_ELIMINATION")
                if stat.zone_captures > 0:
                    bonus_xp += _unlock_achievement_if_missing(db, stat.user_id, "ZONE_MASTER")
                if stat.is_winner:
                    bonus_xp += _unlock_achievement_if_missing(db, stat.user_id, "VICTORY_LAP")
                profile.xp += bonus_xp
                profile.level = compute_level_for_xp(profile.xp)

    db.add(
        MatchEvent(
            match_id=match.id,
            event_type="match_ended",
            actor_user_id=payload.winner_user_id,
            event_payload={"status": payload.status, "participant_count": len(payload.participants)},
        )
    )
    db.commit()
    return _load_match(db, match.id)
