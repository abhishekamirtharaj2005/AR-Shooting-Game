import uuid

from fastapi import APIRouter, Depends, HTTPException, Query, status
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.core.security import require_admin_user, require_dedicated_server
from app.db.base import utc_now
from app.db.models import SecurityEvent, User
from app.db.session import get_db
from app.schemas.api_schemas import (
    SecurityEventIngestRequest,
    SecurityEventResponse,
    SecurityEventReviewRequest,
)

router = APIRouter(prefix="/security", tags=["security"])


@router.post(
    "/events",
    response_model=SecurityEventResponse,
    status_code=status.HTTP_201_CREATED,
    dependencies=[Depends(require_dedicated_server)],
)
def ingest_security_event(
    payload: SecurityEventIngestRequest,
    db: Session = Depends(get_db),
) -> SecurityEvent:
    """Server-only endpoint for discrete security, anti-cheat, tracking anomaly, and safety events."""
    ev = SecurityEvent(
        match_id=payload.match_id,
        user_id=payload.user_id,
        event_type=payload.event_type,
        severity=payload.severity,
        source="game_server",
        tracking_confidence=payload.tracking_confidence,
        recommended_action=payload.recommended_action,
        details=payload.details,
        review_status="open",
    )
    db.add(ev)
    db.commit()
    db.refresh(ev)
    return ev


@router.get("/events", response_model=list[SecurityEventResponse])
def list_security_events(
    match_id: uuid.UUID | None = Query(default=None),
    user_id: uuid.UUID | None = Query(default=None),
    severity: str | None = Query(default=None, pattern=r"^(info|warning|high|critical)$"),
    review_status: str | None = Query(
        default=None,
        pattern=r"^(open|dismissed_false_positive|confirmed_violation|escalated)$",
    ),
    limit: int = Query(default=50, ge=1, le=200),
    offset: int = Query(default=0, ge=0),
    _admin: User = Depends(require_admin_user),
    db: Session = Depends(get_db),
) -> list[SecurityEvent]:
    """Administrator-only audit query endpoint supporting human review of anti-cheat alerts."""
    stmt = select(SecurityEvent).order_by(SecurityEvent.occurred_at.desc())
    if match_id is not None:
        stmt = stmt.where(SecurityEvent.match_id == match_id)
    if user_id is not None:
        stmt = stmt.where(SecurityEvent.user_id == user_id)
    if severity is not None:
        stmt = stmt.where(SecurityEvent.severity == severity)
    if review_status is not None:
        stmt = stmt.where(SecurityEvent.review_status == review_status)
    return list(db.scalars(stmt.limit(limit).offset(offset)).all())


@router.post("/events/{event_id}/review", response_model=SecurityEventResponse)
def review_security_event(
    event_id: uuid.UUID,
    payload: SecurityEventReviewRequest,
    admin: User = Depends(require_admin_user),
    db: Session = Depends(get_db),
) -> SecurityEvent:
    """Human administrator review action. Anti-cheat anomalies NEVER trigger automatic permanent bans."""
    ev = db.scalar(select(SecurityEvent).where(SecurityEvent.id == event_id))
    if ev is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Security event not found.")

    ev.review_status = payload.review_status
    ev.review_notes = payload.review_notes
    ev.reviewed_by_user_id = admin.id
    ev.reviewed_at = utc_now()
    db.commit()
    db.refresh(ev)
    return ev
