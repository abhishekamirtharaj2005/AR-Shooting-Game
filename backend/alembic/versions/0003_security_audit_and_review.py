"""Add security_events audit table and matches.is_restricted flag.

Revision ID: 0003_security_audit_and_review
Revises: 0002_game_modes_and_progression
Create Date: 2026-12-19
"""
from typing import Sequence, Union

import sqlalchemy as sa
from alembic import op

revision: str = "0003_security_audit_and_review"
down_revision: Union[str, None] = "0002_game_modes_and_progression"
branch_labels: Union[str, Sequence[str], None] = None
depends_on: Union[str, Sequence[str], None] = None


def upgrade() -> None:
    with op.batch_alter_table("matches") as batch_op:
        batch_op.add_column(sa.Column("is_restricted", sa.Boolean(), nullable=False, server_default=sa.false()))

    op.create_table(
        "security_events",
        sa.Column("id", sa.Uuid(as_uuid=True), primary_key=True, nullable=False),
        sa.Column("match_id", sa.Uuid(as_uuid=True), sa.ForeignKey("matches.id", ondelete="SET NULL"), nullable=True),
        sa.Column("user_id", sa.Uuid(as_uuid=True), sa.ForeignKey("users.id", ondelete="SET NULL"), nullable=True),
        sa.Column("event_type", sa.String(length=64), nullable=False),
        sa.Column("severity", sa.String(length=16), nullable=False),
        sa.Column("source", sa.String(length=24), nullable=False, server_default="game_server"),
        sa.Column("tracking_confidence", sa.Float(), nullable=True),
        sa.Column("recommended_action", sa.String(length=32), nullable=False, server_default="log_only"),
        sa.Column("details", sa.JSON(), nullable=False),
        sa.Column("review_status", sa.String(length=24), nullable=False, server_default="open"),
        sa.Column(
            "reviewed_by_user_id",
            sa.Uuid(as_uuid=True),
            sa.ForeignKey("users.id", ondelete="SET NULL"),
            nullable=True,
        ),
        sa.Column("reviewed_at", sa.DateTime(timezone=True), nullable=True),
        sa.Column("review_notes", sa.Text(), nullable=True),
        sa.Column("occurred_at", sa.DateTime(timezone=True), nullable=False),
        sa.CheckConstraint("severity IN ('info', 'warning', 'high', 'critical')", name="ck_security_event_severity"),
        sa.CheckConstraint("source IN ('game_server', 'backend_api', 'admin')", name="ck_security_event_source"),
        sa.CheckConstraint(
            "review_status IN ('open', 'dismissed_false_positive', 'confirmed_violation', 'escalated')",
            name="ck_security_event_review_status",
        ),
    )
    op.create_index("ix_security_events_match_id", "security_events", ["match_id"])
    op.create_index("ix_security_events_user_id", "security_events", ["user_id"])
    op.create_index("ix_security_events_event_type", "security_events", ["event_type"])
    op.create_index("ix_security_events_severity", "security_events", ["severity"])
    op.create_index("ix_security_events_review_status", "security_events", ["review_status"])
    op.create_index("ix_security_events_occurred_at", "security_events", ["occurred_at"])


def downgrade() -> None:
    op.drop_index("ix_security_events_occurred_at", table_name="security_events")
    op.drop_index("ix_security_events_review_status", table_name="security_events")
    op.drop_index("ix_security_events_severity", table_name="security_events")
    op.drop_index("ix_security_events_event_type", table_name="security_events")
    op.drop_index("ix_security_events_user_id", table_name="security_events")
    op.drop_index("ix_security_events_match_id", table_name="security_events")
    op.drop_table("security_events")

    with op.batch_alter_table("matches") as batch_op:
        batch_op.drop_column("is_restricted")
