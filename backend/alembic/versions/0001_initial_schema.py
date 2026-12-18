"""Initial Project Photon schema (10 core tables, no high-frequency tracking telemetry).

Revision ID: 0001_initial_schema
Revises:
Create Date: 2026-12-19
"""
from typing import Sequence, Union

import sqlalchemy as sa
from alembic import op

revision: str = "0001_initial_schema"
down_revision: Union[str, None] = None
branch_labels: Union[str, Sequence[str], None] = None
depends_on: Union[str, Sequence[str], None] = None


def upgrade() -> None:
    op.create_table(
        "users",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("firebase_uid", sa.String(length=128), nullable=False),
        sa.Column("email", sa.String(length=320), nullable=True),
        sa.Column("is_active", sa.Boolean(), nullable=False, server_default=sa.true()),
        sa.Column("is_admin", sa.Boolean(), nullable=False, server_default=sa.false()),
        sa.Column("last_login_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_index("ix_users_firebase_uid", "users", ["firebase_uid"], unique=True)
    op.create_index("ix_users_email", "users", ["email"], unique=True)

    op.create_table(
        "player_profiles",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="CASCADE"), nullable=False, unique=True),
        sa.Column("username", sa.String(length=24), nullable=False),
        sa.Column("username_normalized", sa.String(length=24), nullable=False),
        sa.Column("display_name", sa.String(length=48), nullable=False),
        sa.Column("avatar_url", sa.String(length=512), nullable=True),
        sa.Column("total_matches", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("total_wins", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("total_kills", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("total_deaths", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("total_shots_fired", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("total_shots_hit", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("xp", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_index("ix_player_profiles_username_normalized", "player_profiles", ["username_normalized"], unique=True)

    op.create_table(
        "arenas",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("owner_user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="RESTRICT"), nullable=False),
        sa.Column("name", sa.String(length=80), nullable=False),
        sa.Column("description", sa.Text(), nullable=False, server_default=""),
        sa.Column("width_meters", sa.Float(), nullable=False),
        sa.Column("length_meters", sa.Float(), nullable=False),
        sa.Column("is_public", sa.Boolean(), nullable=False, server_default=sa.true()),
        sa.Column("is_active", sa.Boolean(), nullable=False, server_default=sa.true()),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
        sa.CheckConstraint("width_meters >= 2.0 AND width_meters <= 500.0", name="ck_arena_width"),
        sa.CheckConstraint("length_meters >= 2.0 AND length_meters <= 500.0", name="ck_arena_length"),
    )
    op.create_index("ix_arenas_owner_user_id", "arenas", ["owner_user_id"])

    op.create_table(
        "arena_markers",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("arena_id", sa.Uuid(as_uuid=True), sa.ForeignKey("arenas.id", ondelete="CASCADE"), nullable=False),
        sa.Column("marker_code", sa.String(length=64), nullable=False),
        sa.Column("display_name", sa.String(length=80), nullable=False),
        sa.Column("pos_x", sa.Float(), nullable=False, server_default="0"),
        sa.Column("pos_y", sa.Float(), nullable=False, server_default="1.2"),
        sa.Column("pos_z", sa.Float(), nullable=False, server_default="0"),
        sa.Column("yaw_degrees", sa.Float(), nullable=False, server_default="0"),
        sa.Column("physical_width_meters", sa.Float(), nullable=False, server_default="0.25"),
        sa.Column("physical_height_meters", sa.Float(), nullable=False, server_default="0.25"),
        sa.Column("is_primary_origin", sa.Boolean(), nullable=False, server_default=sa.false()),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.UniqueConstraint("arena_id", "marker_code", name="uq_arena_marker_code"),
        sa.CheckConstraint("physical_width_meters > 0.01 AND physical_height_meters > 0.01", name="ck_marker_size"),
    )
    op.create_index("ix_arena_markers_arena_id", "arena_markers", ["arena_id"])

    op.create_table(
        "weapons",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("weapon_code", sa.String(length=64), nullable=False),
        sa.Column("display_name", sa.String(length=80), nullable=False),
        sa.Column("base_damage", sa.Integer(), nullable=False),
        sa.Column("headshot_multiplier", sa.Float(), nullable=False, server_default="1.5"),
        sa.Column("limb_multiplier", sa.Float(), nullable=False, server_default="0.75"),
        sa.Column("magazine_size", sa.Integer(), nullable=False),
        sa.Column("fire_cooldown_seconds", sa.Float(), nullable=False),
        sa.Column("reload_duration_seconds", sa.Float(), nullable=False),
        sa.Column("max_range_meters", sa.Float(), nullable=False, server_default="35.0"),
        sa.Column("beam_duration_seconds", sa.Float(), nullable=False, server_default="0.12"),
        sa.Column("beam_color_hex", sa.String(length=16), nullable=False, server_default="#0CE0FF"),
        sa.Column("allow_auto_fire", sa.Boolean(), nullable=False, server_default=sa.false()),
        sa.Column("is_active", sa.Boolean(), nullable=False, server_default=sa.true()),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
        sa.CheckConstraint("base_damage > 0", name="ck_weapon_base_damage"),
        sa.CheckConstraint("magazine_size > 0", name="ck_weapon_mag_size"),
        sa.CheckConstraint("fire_cooldown_seconds >= 0.04", name="ck_weapon_cooldown"),
    )
    op.create_index("ix_weapons_weapon_code", "weapons", ["weapon_code"], unique=True)

    op.create_table(
        "matches",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("room_code", sa.String(length=12), nullable=False),
        sa.Column("arena_id", sa.Uuid(as_uuid=True), sa.ForeignKey("arenas.id", ondelete="RESTRICT"), nullable=False),
        sa.Column("created_by_user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="RESTRICT"), nullable=False),
        sa.Column("environment_mode", sa.String(length=16), nullable=False, server_default="local_wifi"),
        sa.Column("status", sa.String(length=16), nullable=False, server_default="waiting"),
        sa.Column("max_players", sa.Integer(), nullable=False, server_default="4"),
        sa.Column("started_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column("ended_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column("winner_user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="SET NULL"), nullable=True),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("updated_at", sa.DateTime(timezone=True), nullable=False),
        sa.CheckConstraint("max_players >= 2 AND max_players <= 16", name="ck_match_max_players"),
        sa.CheckConstraint("environment_mode IN ('local_wifi', 'internet')", name="ck_match_env_mode"),
        sa.CheckConstraint("status IN ('waiting', 'active', 'completed', 'aborted')", name="ck_match_status"),
    )
    op.create_index("ix_matches_room_code", "matches", ["room_code"], unique=True)
    op.create_index("ix_matches_arena_id", "matches", ["arena_id"])
    op.create_index("ix_matches_created_by_user_id", "matches", ["created_by_user_id"])
    op.create_index("ix_matches_status", "matches", ["status"])

    op.create_table(
        "match_participants",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("match_id", sa.Uuid(as_uuid=True), sa.ForeignKey("matches.id", ondelete="CASCADE"), nullable=False),
        sa.Column("user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="CASCADE"), nullable=False),
        sa.Column("team", sa.String(length=16), nullable=False, server_default="none"),
        sa.Column("kills", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("deaths", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("shots_fired", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("shots_hit", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("damage_dealt", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("is_winner", sa.Boolean(), nullable=False, server_default=sa.false()),
        sa.Column("joined_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("left_at", sa.DateTime(timezone=True), nullable=True),
        sa.UniqueConstraint("match_id", "user_id", name="uq_match_participant"),
        sa.CheckConstraint("team IN ('none', 'alpha', 'beta')", name="ck_participant_team"),
    )
    op.create_index("ix_match_participants_match_id", "match_participants", ["match_id"])
    op.create_index("ix_match_participants_user_id", "match_participants", ["user_id"])

    op.create_table(
        "match_events",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("match_id", sa.Uuid(as_uuid=True), sa.ForeignKey("matches.id", ondelete="CASCADE"), nullable=False),
        sa.Column("event_type", sa.String(length=48), nullable=False),
        sa.Column("actor_user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="SET NULL"), nullable=True),
        sa.Column("target_user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="SET NULL"), nullable=True),
        sa.Column("weapon_code", sa.String(length=64), nullable=True),
        sa.Column("event_payload", sa.JSON(), nullable=False),
        sa.Column("occurred_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_index("ix_match_events_match_id", "match_events", ["match_id"])
    op.create_index("ix_match_events_event_type", "match_events", ["event_type"])

    op.create_table(
        "achievements",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("code", sa.String(length=64), nullable=False),
        sa.Column("title", sa.String(length=80), nullable=False),
        sa.Column("description", sa.Text(), nullable=False),
        sa.Column("xp_reward", sa.Integer(), nullable=False, server_default="100"),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_index("ix_achievements_code", "achievements", ["code"], unique=True)

    op.create_table(
        "player_achievements",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="CASCADE"), nullable=False),
        sa.Column("achievement_id", sa.Uuid(as_uuid=True), sa.ForeignKey("achievements.id", ondelete="CASCADE"), nullable=False),
        sa.Column("unlocked_at", sa.DateTime(timezone=True), nullable=False),
        sa.UniqueConstraint("user_id", "achievement_id", name="uq_player_achievement"),
    )
    op.create_index("ix_player_achievements_user_id", "player_achievements", ["user_id"])
    op.create_index("ix_player_achievements_achievement_id", "player_achievements", ["achievement_id"])


def downgrade() -> None:
    op.drop_table("player_achievements")
    op.drop_table("achievements")
    op.drop_table("match_events")
    op.drop_table("match_participants")
    op.drop_table("matches")
    op.drop_table("weapons")
    op.drop_table("arena_markers")
    op.drop_table("arenas")
    op.drop_table("player_profiles")
    op.drop_table("users")
