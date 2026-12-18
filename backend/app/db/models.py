import uuid
from datetime import datetime
from typing import Any

from sqlalchemy import (
    JSON,
    Boolean,
    CheckConstraint,
    DateTime,
    Float,
    ForeignKey,
    Integer,
    String,
    Text,
    UniqueConstraint,
    Uuid,
)
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.db.base import Base, TimestampMixin, utc_now


class User(Base, TimestampMixin):
    __tablename__ = "users"

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    firebase_uid: Mapped[str] = mapped_column(String(128), unique=True, index=True, nullable=False)
    email: Mapped[str | None] = mapped_column(String(320), unique=True, index=True, nullable=True)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)
    is_admin: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    last_login_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)

    profile: Mapped["PlayerProfile | None"] = relationship(
        back_populates="user", uselist=False, cascade="all, delete-orphan"
    )
    unlocked_achievements: Mapped[list["PlayerAchievement"]] = relationship(
        back_populates="user", cascade="all, delete-orphan"
    )


class PlayerProfile(Base, TimestampMixin):
    __tablename__ = "player_profiles"

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), unique=True, nullable=False
    )
    username: Mapped[str] = mapped_column(String(24), nullable=False)
    username_normalized: Mapped[str] = mapped_column(String(24), unique=True, index=True, nullable=False)
    display_name: Mapped[str] = mapped_column(String(48), nullable=False)
    avatar_url: Mapped[str | None] = mapped_column(String(512), nullable=True)

    total_matches: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    total_wins: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    total_kills: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    total_deaths: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    total_shots_fired: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    total_shots_hit: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    xp: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    level: Mapped[int] = mapped_column(Integer, default=1, nullable=False)

    user: Mapped["User"] = relationship(back_populates="profile")


class Arena(Base, TimestampMixin):
    __tablename__ = "arenas"
    __table_args__ = (
        CheckConstraint("width_meters >= 2.0 AND width_meters <= 500.0", name="ck_arena_width"),
        CheckConstraint("length_meters >= 2.0 AND length_meters <= 500.0", name="ck_arena_length"),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    owner_user_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="RESTRICT"), index=True, nullable=False
    )
    name: Mapped[str] = mapped_column(String(80), nullable=False)
    description: Mapped[str] = mapped_column(Text, default="", nullable=False)
    width_meters: Mapped[float] = mapped_column(Float, nullable=False)
    length_meters: Mapped[float] = mapped_column(Float, nullable=False)
    is_public: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)

    markers: Mapped[list["ArenaMarker"]] = relationship(
        back_populates="arena", cascade="all, delete-orphan"
    )


class ArenaMarker(Base):
    __tablename__ = "arena_markers"
    __table_args__ = (
        UniqueConstraint("arena_id", "marker_code", name="uq_arena_marker_code"),
        CheckConstraint("physical_width_meters > 0.01 AND physical_height_meters > 0.01", name="ck_marker_size"),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    arena_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("arenas.id", ondelete="CASCADE"), index=True, nullable=False
    )
    marker_code: Mapped[str] = mapped_column(String(64), nullable=False)
    display_name: Mapped[str] = mapped_column(String(80), nullable=False)
    pos_x: Mapped[float] = mapped_column(Float, default=0.0, nullable=False)
    pos_y: Mapped[float] = mapped_column(Float, default=1.2, nullable=False)
    pos_z: Mapped[float] = mapped_column(Float, default=0.0, nullable=False)
    yaw_degrees: Mapped[float] = mapped_column(Float, default=0.0, nullable=False)
    physical_width_meters: Mapped[float] = mapped_column(Float, default=0.25, nullable=False)
    physical_height_meters: Mapped[float] = mapped_column(Float, default=0.25, nullable=False)
    is_primary_origin: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, nullable=False)

    arena: Mapped["Arena"] = relationship(back_populates="markers")


class Weapon(Base, TimestampMixin):
    __tablename__ = "weapons"
    __table_args__ = (
        CheckConstraint("base_damage > 0", name="ck_weapon_base_damage"),
        CheckConstraint("magazine_size > 0", name="ck_weapon_mag_size"),
        CheckConstraint("fire_cooldown_seconds >= 0.04", name="ck_weapon_cooldown"),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    weapon_code: Mapped[str] = mapped_column(String(64), unique=True, index=True, nullable=False)
    display_name: Mapped[str] = mapped_column(String(80), nullable=False)
    base_damage: Mapped[int] = mapped_column(Integer, nullable=False)
    headshot_multiplier: Mapped[float] = mapped_column(Float, default=1.5, nullable=False)
    limb_multiplier: Mapped[float] = mapped_column(Float, default=0.75, nullable=False)
    magazine_size: Mapped[int] = mapped_column(Integer, nullable=False)
    fire_cooldown_seconds: Mapped[float] = mapped_column(Float, nullable=False)
    reload_duration_seconds: Mapped[float] = mapped_column(Float, nullable=False)
    max_range_meters: Mapped[float] = mapped_column(Float, default=35.0, nullable=False)
    beam_duration_seconds: Mapped[float] = mapped_column(Float, default=0.12, nullable=False)
    beam_color_hex: Mapped[str] = mapped_column(String(16), default="#0CE0FF", nullable=False)
    allow_auto_fire: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    unlock_level: Mapped[int] = mapped_column(Integer, default=1, nullable=False)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)


class Match(Base, TimestampMixin):
    __tablename__ = "matches"
    __table_args__ = (
        CheckConstraint("max_players >= 2 AND max_players <= 16", name="ck_match_max_players"),
        CheckConstraint("environment_mode IN ('local_wifi', 'internet')", name="ck_match_env_mode"),
        CheckConstraint("status IN ('waiting', 'active', 'completed', 'aborted')", name="ck_match_status"),
        CheckConstraint(
            "game_mode IN ('free_for_all', 'team_deathmatch', 'capture_the_zone', 'survival')",
            name="ck_match_game_mode",
        ),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    room_code: Mapped[str] = mapped_column(String(12), unique=True, index=True, nullable=False)
    arena_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("arenas.id", ondelete="RESTRICT"), index=True, nullable=False
    )
    created_by_user_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="RESTRICT"), index=True, nullable=False
    )
    game_mode: Mapped[str] = mapped_column(String(32), default="free_for_all", nullable=False)
    duration_seconds: Mapped[int] = mapped_column(Integer, default=240, nullable=False)
    target_score: Mapped[int] = mapped_column(Integer, default=15, nullable=False)
    environment_mode: Mapped[str] = mapped_column(String(16), default="local_wifi", nullable=False)
    is_restricted: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    status: Mapped[str] = mapped_column(String(16), default="waiting", index=True, nullable=False)
    max_players: Mapped[int] = mapped_column(Integer, default=4, nullable=False)
    started_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    ended_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    winner_user_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )

    participants: Mapped[list["MatchParticipant"]] = relationship(
        back_populates="match", cascade="all, delete-orphan"
    )
    events: Mapped[list["MatchEvent"]] = relationship(
        back_populates="match", cascade="all, delete-orphan"
    )


class MatchParticipant(Base):
    __tablename__ = "match_participants"
    __table_args__ = (
        UniqueConstraint("match_id", "user_id", name="uq_match_participant"),
        CheckConstraint("team IN ('none', 'alpha', 'beta')", name="ck_participant_team"),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    match_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("matches.id", ondelete="CASCADE"), index=True, nullable=False
    )
    user_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), index=True, nullable=False
    )
    team: Mapped[str] = mapped_column(String(16), default="none", nullable=False)
    kills: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    deaths: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    score: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    zone_captures: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    shots_fired: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    shots_hit: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    damage_dealt: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    is_winner: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    joined_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, nullable=False)
    left_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)

    match: Mapped["Match"] = relationship(back_populates="participants")


class MatchEvent(Base):
    """Discrete server-authoritative match lifecycle/combat events ONLY.
    High-frequency player tracking/pose telemetry MUST NEVER be written to PostgreSQL.
    """

    __tablename__ = "match_events"

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    match_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("matches.id", ondelete="CASCADE"), index=True, nullable=False
    )
    event_type: Mapped[str] = mapped_column(String(48), index=True, nullable=False)
    actor_user_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )
    target_user_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )
    weapon_code: Mapped[str | None] = mapped_column(String(64), nullable=True)
    event_payload: Mapped[dict[str, Any]] = mapped_column(JSON, default=dict, nullable=False)
    occurred_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, nullable=False)

    match: Mapped["Match"] = relationship(back_populates="events")


class Achievement(Base):
    __tablename__ = "achievements"

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    code: Mapped[str] = mapped_column(String(64), unique=True, index=True, nullable=False)
    title: Mapped[str] = mapped_column(String(80), nullable=False)
    description: Mapped[str] = mapped_column(Text, nullable=False)
    xp_reward: Mapped[int] = mapped_column(Integer, default=100, nullable=False)
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, nullable=False)


class PlayerAchievement(Base):
    __tablename__ = "player_achievements"
    __table_args__ = (UniqueConstraint("user_id", "achievement_id", name="uq_player_achievement"),)

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="CASCADE"), index=True, nullable=False
    )
    achievement_id: Mapped[uuid.UUID] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("achievements.id", ondelete="CASCADE"), index=True, nullable=False
    )
    unlocked_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, nullable=False)

    user: Mapped["User"] = relationship(back_populates="unlocked_achievements")
    achievement: Mapped["Achievement"] = relationship()


class SecurityEvent(Base):
    """Discrete anti-cheat, security, tracking anomaly, and arena safety audit log.
    Supports human administrator review without automatic permanent bans.
    High-frequency raw pose telemetry MUST NEVER be stored here.
    """

    __tablename__ = "security_events"
    __table_args__ = (
        CheckConstraint("severity IN ('info', 'warning', 'high', 'critical')", name="ck_security_event_severity"),
        CheckConstraint("source IN ('game_server', 'backend_api', 'admin')", name="ck_security_event_source"),
        CheckConstraint(
            "review_status IN ('open', 'dismissed_false_positive', 'confirmed_violation', 'escalated')",
            name="ck_security_event_review_status",
        ),
    )

    id: Mapped[uuid.UUID] = mapped_column(Uuid(as_uuid=True), primary_key=True, default=uuid.uuid4)
    match_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("matches.id", ondelete="SET NULL"), index=True, nullable=True
    )
    user_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="SET NULL"), index=True, nullable=True
    )
    event_type: Mapped[str] = mapped_column(String(64), index=True, nullable=False)
    severity: Mapped[str] = mapped_column(String(16), index=True, nullable=False)
    source: Mapped[str] = mapped_column(String(24), default="game_server", nullable=False)
    tracking_confidence: Mapped[float | None] = mapped_column(Float, nullable=True)
    recommended_action: Mapped[str] = mapped_column(String(32), default="log_only", nullable=False)
    details: Mapped[dict[str, Any]] = mapped_column(JSON, default=dict, nullable=False)
    review_status: Mapped[str] = mapped_column(String(24), default="open", index=True, nullable=False)
    reviewed_by_user_id: Mapped[uuid.UUID | None] = mapped_column(
        Uuid(as_uuid=True), ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )
    reviewed_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    review_notes: Mapped[str | None] = mapped_column(Text, nullable=True)
    occurred_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utc_now, index=True, nullable=False)
