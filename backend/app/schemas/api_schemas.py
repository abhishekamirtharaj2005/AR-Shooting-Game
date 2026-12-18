import uuid
from datetime import datetime
from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field, field_validator

from app.core.username import validate_username


class StrictRequestModel(BaseModel):
    model_config = ConfigDict(extra="forbid", str_strip_whitespace=True)


class HealthResponse(BaseModel):
    status: str
    service: str
    database: str


class RegisterRequest(StrictRequestModel):
    username: str = Field(min_length=3, max_length=24)
    display_name: str | None = Field(default=None, min_length=1, max_length=48)
    avatar_url: str | None = Field(default=None, max_length=512)

    @field_validator("username")
    @classmethod
    def check_username(cls, v: str) -> str:
        display, _ = validate_username(v)
        return display


class ProfileUpdateRequest(StrictRequestModel):
    username: str | None = Field(default=None, min_length=3, max_length=24)
    display_name: str | None = Field(default=None, min_length=1, max_length=48)
    avatar_url: str | None = Field(default=None, max_length=512)

    @field_validator("username")
    @classmethod
    def check_username(cls, v: str | None) -> str | None:
        if v is None:
            return None
        display, _ = validate_username(v)
        return display


class PlayerProfileResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    user_id: uuid.UUID
    username: str
    display_name: str
    avatar_url: str | None
    total_matches: int
    total_wins: int
    total_kills: int
    total_deaths: int
    total_shots_fired: int
    total_shots_hit: int
    xp: int
    level: int


class LockedWeaponInfo(BaseModel):
    weapon_code: str
    display_name: str
    required_level: int


class PlayerProgressionResponse(BaseModel):
    user_id: uuid.UUID
    username: str
    xp: int
    level: int
    next_level_xp: int
    total_matches: int
    total_wins: int
    total_kills: int
    total_deaths: int
    unlocked_weapon_codes: list[str]
    locked_weapons: list[LockedWeaponInfo]


class UserResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    firebase_uid: str
    email: str | None
    is_active: bool
    last_login_at: datetime | None
    profile: PlayerProfileResponse | None


class ArenaMarkerCreateRequest(StrictRequestModel):
    marker_code: str = Field(min_length=2, max_length=64, pattern=r"^[A-Za-z0-9_\-]+$")
    display_name: str = Field(min_length=1, max_length=80)
    pos_x: float = Field(ge=-500.0, le=500.0)
    pos_y: float = Field(ge=-50.0, le=100.0)
    pos_z: float = Field(ge=-500.0, le=500.0)
    yaw_degrees: float = Field(ge=-360.0, le=360.0)
    physical_width_meters: float = Field(default=0.25, gt=0.01, le=10.0)
    physical_height_meters: float = Field(default=0.25, gt=0.01, le=10.0)
    is_primary_origin: bool = False


class ArenaMarkerResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    arena_id: uuid.UUID
    marker_code: str
    display_name: str
    pos_x: float
    pos_y: float
    pos_z: float
    yaw_degrees: float
    physical_width_meters: float
    physical_height_meters: float
    is_primary_origin: bool


class ArenaCreateRequest(StrictRequestModel):
    name: str = Field(min_length=2, max_length=80)
    description: str = Field(default="", max_length=500)
    width_meters: float = Field(ge=2.0, le=500.0)
    length_meters: float = Field(ge=2.0, le=500.0)
    is_public: bool = True


class ArenaResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    owner_user_id: uuid.UUID
    name: str
    description: str
    width_meters: float
    length_meters: float
    is_public: bool
    is_active: bool
    markers: list[ArenaMarkerResponse] = Field(default_factory=list)


class WeaponResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    weapon_code: str
    display_name: str
    base_damage: int
    headshot_multiplier: float
    limb_multiplier: float
    magazine_size: int
    fire_cooldown_seconds: float
    reload_duration_seconds: float
    max_range_meters: float
    beam_duration_seconds: float
    beam_color_hex: str
    allow_auto_fire: bool
    unlock_level: int
    is_active: bool


class MatchCreateRequest(StrictRequestModel):
    arena_id: uuid.UUID
    room_code: str | None = Field(default=None, min_length=4, max_length=12, pattern=r"^[A-Za-z0-9]+$")
    game_mode: Literal["free_for_all", "team_deathmatch", "capture_the_zone", "survival"] = "free_for_all"
    duration_seconds: int = Field(default=240, ge=30, le=3600)
    target_score: int = Field(default=15, ge=1, le=1000)
    environment_mode: Literal["local_wifi", "internet"] = "local_wifi"
    is_restricted: bool = False
    max_players: int = Field(default=4, ge=2, le=16)


class ParticipantJoinRequest(StrictRequestModel):
    team: Literal["none", "alpha", "beta"] = "none"
    room_code: str | None = Field(default=None, min_length=4, max_length=12, pattern=r"^[A-Za-z0-9]+$")


class MatchEventIngestRequest(StrictRequestModel):
    """Server-only discrete event ingestion (rejects high-frequency pose/tracking telemetry)."""

    event_type: Literal["match_started", "player_joined", "player_left", "elimination", "match_ended"]
    actor_user_id: uuid.UUID | None = None
    target_user_id: uuid.UUID | None = None
    weapon_code: str | None = Field(default=None, max_length=64)
    event_payload: dict[str, Any] = Field(default_factory=dict)


class ServerParticipantFinalStats(StrictRequestModel):
    user_id: uuid.UUID
    team: Literal["none", "alpha", "beta"] = "none"
    kills: int = Field(ge=0, le=1000)
    deaths: int = Field(ge=0, le=1000)
    score: int = Field(default=0, ge=0, le=100000)
    zone_captures: int = Field(default=0, ge=0, le=1000)
    shots_fired: int = Field(ge=0, le=100000)
    shots_hit: int = Field(ge=0, le=100000)
    damage_dealt: int = Field(ge=0, le=1000000)
    is_winner: bool = False


class MatchFinalizeRequest(StrictRequestModel):
    """Authoritative final match scoreboard submitted exclusively by the dedicated Unity game server."""

    status: Literal["completed", "aborted"] = "completed"
    winner_user_id: uuid.UUID | None = None
    participants: list[ServerParticipantFinalStats] = Field(min_length=1, max_length=16)


class MatchParticipantResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    match_id: uuid.UUID
    user_id: uuid.UUID
    team: str
    kills: int
    deaths: int
    score: int
    zone_captures: int
    shots_fired: int
    shots_hit: int
    damage_dealt: int
    is_winner: bool
    joined_at: datetime
    left_at: datetime | None


class MatchEventResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    match_id: uuid.UUID
    event_type: str
    actor_user_id: uuid.UUID | None
    target_user_id: uuid.UUID | None
    weapon_code: str | None
    event_payload: dict[str, Any]
    occurred_at: datetime


class MatchResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    room_code: str
    arena_id: uuid.UUID
    created_by_user_id: uuid.UUID
    environment_mode: str
    is_restricted: bool
    game_mode: str
    duration_seconds: int
    target_score: int
    status: str
    max_players: int
    started_at: datetime | None
    ended_at: datetime | None
    winner_user_id: uuid.UUID | None
    created_at: datetime
    participants: list[MatchParticipantResponse] = Field(default_factory=list)


class LeaderboardEntryResponse(BaseModel):
    rank: int
    user_id: uuid.UUID
    username: str
    display_name: str
    total_wins: int
    total_kills: int
    total_deaths: int
    total_matches: int
    xp: int
    level: int


class AchievementResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    code: str
    title: str
    description: str
    xp_reward: int


class PlayerAchievementResponse(BaseModel):
    achievement: AchievementResponse
    unlocked_at: datetime


_FORBIDDEN_TELEMETRY_KEYS = frozenset({"poses", "pose_samples", "raw_pose_stream", "tracking_frames", "sensor_stream"})


class SecurityEventIngestRequest(StrictRequestModel):
    """Server-only discrete security/anti-cheat/safety event ingestion (rejects raw pose streams)."""

    match_id: uuid.UUID | None = None
    user_id: uuid.UUID | None = None
    event_type: Literal[
        "forged_damage_attempt",
        "invalid_fire_rate",
        "duplicate_shot_event",
        "invalid_shot_sequence",
        "invalid_weapon_id",
        "out_of_ammo_attempt",
        "replay_attack_detected",
        "unauthorized_join_attempt",
        "rate_limit_exceeded",
        "impossible_pose_jump",
        "inconsistent_movement_pattern",
        "pose_timestamp_invalid",
        "tracking_confidence_failure",
        "arena_boundary_violation",
        "disconnect_abuse_detected",
        "match_membership_denied",
        "emergency_stop_activated",
        "manual_pause_activated",
        "look_up_safety_warning",
    ]
    severity: Literal["info", "warning", "high", "critical"] = "warning"
    tracking_confidence: float | None = Field(default=None, ge=0.0, le=1.0)
    recommended_action: Literal[
        "log_only",
        "reject_request",
        "pause_combat",
        "temp_throttle",
        "flag_for_admin_review",
    ] = "log_only"
    details: dict[str, Any] = Field(default_factory=dict)

    @field_validator("details")
    @classmethod
    def reject_raw_pose_streams(cls, v: dict[str, Any]) -> dict[str, Any]:
        for key in v:
            if key.lower() in _FORBIDDEN_TELEMETRY_KEYS:
                raise ValueError(f"High-frequency telemetry field '{key}' is not permitted in security_events.")
        return v


class SecurityEventReviewRequest(StrictRequestModel):
    review_status: Literal["dismissed_false_positive", "confirmed_violation", "escalated"]
    review_notes: str = Field(default="", max_length=1000)


class SecurityEventResponse(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: uuid.UUID
    match_id: uuid.UUID | None
    user_id: uuid.UUID | None
    event_type: str
    severity: str
    source: str
    tracking_confidence: float | None
    recommended_action: str
    details: dict[str, Any]
    review_status: str
    reviewed_by_user_id: uuid.UUID | None
    reviewed_at: datetime | None
    review_notes: str | None
    occurred_at: datetime
