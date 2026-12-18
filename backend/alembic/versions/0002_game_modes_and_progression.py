"""Add game mode configuration and player progression columns.

Revision ID: 0002_game_modes_and_progression
Revises: 0001_initial_schema
Create Date: 2026-12-19
"""
from typing import Sequence, Union

import sqlalchemy as sa
from alembic import op

revision: str = "0002_game_modes_and_progression"
down_revision: Union[str, None] = "0001_initial_schema"
branch_labels: Union[str, Sequence[str], None] = None
depends_on: Union[str, Sequence[str], None] = None


def upgrade() -> None:
    with op.batch_alter_table("player_profiles") as batch_op:
        batch_op.add_column(sa.Column("level", sa.Integer(), nullable=False, server_default="1"))

    with op.batch_alter_table("weapons") as batch_op:
        batch_op.add_column(sa.Column("unlock_level", sa.Integer(), nullable=False, server_default="1"))

    with op.batch_alter_table("matches") as batch_op:
        batch_op.add_column(sa.Column("game_mode", sa.String(length=32), nullable=False, server_default="free_for_all"))
        batch_op.add_column(sa.Column("duration_seconds", sa.Integer(), nullable=False, server_default="240"))
        batch_op.add_column(sa.Column("target_score", sa.Integer(), nullable=False, server_default="15"))
        batch_op.create_check_constraint(
            "ck_match_game_mode",
            "game_mode IN ('free_for_all', 'team_deathmatch', 'capture_the_zone', 'survival')",
        )

    with op.batch_alter_table("match_participants") as batch_op:
        batch_op.add_column(sa.Column("score", sa.Integer(), nullable=False, server_default="0"))
        batch_op.add_column(sa.Column("zone_captures", sa.Integer(), nullable=False, server_default="0"))


def downgrade() -> None:
    with op.batch_alter_table("match_participants") as batch_op:
        batch_op.drop_column("zone_captures")
        batch_op.drop_column("score")

    with op.batch_alter_table("matches") as batch_op:
        batch_op.drop_constraint("ck_match_game_mode", type_="check")
        batch_op.drop_column("target_score")
        batch_op.drop_column("duration_seconds")
        batch_op.drop_column("game_mode")

    with op.batch_alter_table("weapons") as batch_op:
        batch_op.drop_column("unlock_level")

    with op.batch_alter_table("player_profiles") as batch_op:
        batch_op.drop_column("level")
