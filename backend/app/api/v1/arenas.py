import uuid

from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy import or_, select
from sqlalchemy.exc import IntegrityError
from sqlalchemy.orm import Session, selectinload

from app.core.security import get_current_user
from app.db.models import Arena, ArenaMarker, User
from app.db.session import get_db
from app.schemas.api_schemas import (
    ArenaCreateRequest,
    ArenaMarkerCreateRequest,
    ArenaMarkerResponse,
    ArenaResponse,
)

router = APIRouter(prefix="/arenas", tags=["arenas"])


@router.get("", response_model=list[ArenaResponse])
def list_arenas(
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> list[Arena]:
    stmt = (
        select(Arena)
        .options(selectinload(Arena.markers))
        .where(Arena.is_active.is_(True))
    )
    if not current_user.is_admin:
        stmt = stmt.where(or_(Arena.is_public.is_(True), Arena.owner_user_id == current_user.id))
    return list(db.scalars(stmt.order_by(Arena.created_at.desc())).all())


@router.post("", response_model=ArenaResponse, status_code=status.HTTP_201_CREATED)
def create_arena(
    payload: ArenaCreateRequest,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> Arena:
    arena = Arena(
        owner_user_id=current_user.id,
        name=payload.name,
        description=payload.description,
        width_meters=payload.width_meters,
        length_meters=payload.length_meters,
        is_public=payload.is_public,
    )
    db.add(arena)
    db.commit()
    return db.scalar(select(Arena).options(selectinload(Arena.markers)).where(Arena.id == arena.id))


@router.get("/{arena_id}", response_model=ArenaResponse)
def get_arena(
    arena_id: uuid.UUID,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> Arena:
    arena = db.scalar(select(Arena).options(selectinload(Arena.markers)).where(Arena.id == arena_id))
    if arena is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Arena not found.")
    if not arena.is_public and arena.owner_user_id != current_user.id and not current_user.is_admin:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Access denied to private arena.")
    return arena


@router.post("/{arena_id}/markers", response_model=ArenaMarkerResponse, status_code=status.HTTP_201_CREATED)
def add_arena_marker(
    arena_id: uuid.UUID,
    payload: ArenaMarkerCreateRequest,
    current_user: User = Depends(get_current_user),
    db: Session = Depends(get_db),
) -> ArenaMarker:
    arena = db.scalar(select(Arena).where(Arena.id == arena_id))
    if arena is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Arena not found.")
    if arena.owner_user_id != current_user.id and not current_user.is_admin:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Only the arena owner can modify markers.")

    marker = ArenaMarker(
        arena_id=arena.id,
        marker_code=payload.marker_code,
        display_name=payload.display_name,
        pos_x=payload.pos_x,
        pos_y=payload.pos_y,
        pos_z=payload.pos_z,
        yaw_degrees=payload.yaw_degrees,
        physical_width_meters=payload.physical_width_meters,
        physical_height_meters=payload.physical_height_meters,
        is_primary_origin=payload.is_primary_origin,
    )
    db.add(marker)
    try:
        db.commit()
    except IntegrityError as exc:
        db.rollback()
        raise HTTPException(
            status_code=status.HTTP_409_CONFLICT,
            detail="Marker code already exists in this arena.",
        ) from exc

    db.refresh(marker)
    return marker
