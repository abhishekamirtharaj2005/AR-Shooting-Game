import json
import logging
import os
import subprocess
import sys

from sqlalchemy import create_engine, inspect

from app.core.logging_config import JsonStructuredFormatter
from app.core.rate_limit import SlidingWindowRateLimiter
from tests.conftest import auth_headers, server_headers

EXPECTED_TABLES = {
    "users",
    "player_profiles",
    "arenas",
    "arena_markers",
    "weapons",
    "matches",
    "match_participants",
    "match_events",
    "achievements",
    "player_achievements",
    "security_events",
}


def test_health_check_and_openapi_docs(client):
    res = client.get("/api/v1/health")
    assert res.status_code == 200
    assert res.json()["status"] == "ok"
    assert res.json()["database"] == "connected"

    docs = client.get("/api/v1/openapi.json")
    assert docs.status_code == 200
    assert "/api/v1/matches/{match_id}/finalize" in docs.json()["paths"]


def test_unauthorized_requests_are_rejected(client):
    assert client.get("/api/v1/auth/me").status_code == 401
    assert client.get("/api/v1/profiles/me", headers={"Authorization": "Basic abc"}).status_code == 401
    assert client.get("/api/v1/profiles/me", headers=auth_headers("forged_invalid_token")).status_code == 401
    assert client.get("/api/v1/weapons").status_code == 401
    assert client.get("/api/v1/matches/history/me").status_code == 401


def test_register_login_profile_and_username_validation(client):
    # Reserved and malformed usernames rejected
    assert client.post("/api/v1/auth/register", json={"username": "admin"}, headers=auth_headers("tok_alice")).status_code == 422
    assert client.post("/api/v1/auth/register", json={"username": "_bad_"}, headers=auth_headers("tok_alice")).status_code == 422
    assert client.post("/api/v1/auth/register", json={"username": "a"}, headers=auth_headers("tok_alice")).status_code == 422
    # Extra spoofed field (e.g., firebase_uid / is_admin) strictly forbidden
    assert (
        client.post(
            "/api/v1/auth/register",
            json={"username": "AliceNova", "firebase_uid": "spoofed_uid", "is_admin": True},
            headers=auth_headers("tok_alice"),
        ).status_code
        == 422
    )

    # Valid registration derives firebase_uid strictly from verified token
    reg = client.post(
        "/api/v1/auth/register",
        json={"username": "AliceNova", "display_name": "Alice N."},
        headers=auth_headers("tok_alice"),
    )
    assert reg.status_code == 201
    data = reg.json()
    assert data["firebase_uid"] == "fb_uid_alice"
    assert data["profile"]["username"] == "AliceNova"

    # Duplicate registration and case-insensitive username collision rejected
    assert client.post("/api/v1/auth/register", json={"username": "OtherName"}, headers=auth_headers("tok_alice")).status_code == 409
    assert client.post("/api/v1/auth/register", json={"username": "alicenova"}, headers=auth_headers("tok_bob")).status_code == 409

    # Login updates last_login_at
    login = client.post("/api/v1/auth/login", headers=auth_headers("tok_alice"))
    assert login.status_code == 200
    assert login.json()["last_login_at"] is not None

    # Profile read & update
    updated = client.patch("/api/v1/profiles/me", json={"display_name": "Nova Prime"}, headers=auth_headers("tok_alice"))
    assert updated.status_code == 200
    assert updated.json()["display_name"] == "Nova Prime"

    by_name = client.get("/api/v1/profiles/alicenova", headers=auth_headers("tok_alice"))
    assert by_name.status_code == 200
    assert by_name.json()["display_name"] == "Nova Prime"


def test_arena_ownership_and_private_access_control(client):
    client.post("/api/v1/auth/register", json={"username": "AliceOne"}, headers=auth_headers("tok_alice"))
    client.post("/api/v1/auth/register", json={"username": "BobTwo"}, headers=auth_headers("tok_bob"))

    arena = client.post(
        "/api/v1/arenas",
        json={"name": "Warehouse Lab", "width_meters": 12.0, "length_meters": 16.0, "is_public": False},
        headers=auth_headers("tok_alice"),
    )
    assert arena.status_code == 201
    arena_id = arena.json()["id"]

    # Bob cannot read Alice's private arena or add markers to it
    assert client.get(f"/api/v1/arenas/{arena_id}", headers=auth_headers("tok_bob")).status_code == 403
    marker_payload = {
        "marker_code": "PHOTON_MARKER_ORIGIN_N",
        "display_name": "North Origin",
        "pos_x": 0.0,
        "pos_y": 1.2,
        "pos_z": 6.0,
        "yaw_degrees": 180.0,
        "is_primary_origin": True,
    }
    assert client.post(f"/api/v1/arenas/{arena_id}/markers", json=marker_payload, headers=auth_headers("tok_bob")).status_code == 403

    # Alice can add markers; duplicate marker_code in same arena rejected
    assert client.post(f"/api/v1/arenas/{arena_id}/markers", json=marker_payload, headers=auth_headers("tok_alice")).status_code == 201
    assert client.post(f"/api/v1/arenas/{arena_id}/markers", json=marker_payload, headers=auth_headers("tok_alice")).status_code == 409


def test_weapons_match_lifecycle_server_authority_history_leaderboard_and_achievements(client):
    alice = client.post("/api/v1/auth/register", json={"username": "AliceAce"}, headers=auth_headers("tok_alice")).json()
    bob = client.post("/api/v1/auth/register", json={"username": "BobVex"}, headers=auth_headers("tok_bob")).json()
    client.post("/api/v1/auth/register", json={"username": "CharlieZ"}, headers=auth_headers("tok_charlie"))

    # Seeded laser-tag weapon configurations available
    weapons = client.get("/api/v1/weapons", headers=auth_headers("tok_alice"))
    assert weapons.status_code == 200
    codes = {w["weapon_code"] for w in weapons.json()}
    assert {"PHOTON_PULSE_MK1", "ION_LANCE_V2", "NOVA_CARBINE_X"}.issubset(codes)

    # Create public arena & match
    arena = client.post(
        "/api/v1/arenas",
        json={"name": "Photon Courtyard", "width_meters": 10.0, "length_meters": 10.0, "is_public": True},
        headers=auth_headers("tok_alice"),
    ).json()

    match_res = client.post(
        "/api/v1/matches",
        json={"arena_id": arena["id"], "room_code": "ARENA1", "environment_mode": "local_wifi", "max_players": 4},
        headers=auth_headers("tok_alice"),
    )
    assert match_res.status_code == 201
    match_id = match_res.json()["id"]

    # Bob joins match
    join = client.post(
        f"/api/v1/matches/{match_id}/participants",
        json={"team": "beta"},
        headers=auth_headers("tok_bob"),
    )
    assert join.status_code == 201

    # Charlie (non-participant) cannot view match details
    assert client.get(f"/api/v1/matches/{match_id}", headers=auth_headers("tok_charlie")).status_code == 403

    # Clients MUST NOT be able to submit authoritative events or match results!
    finalize_payload = {
        "status": "completed",
        "winner_user_id": alice["id"],
        "participants": [
            {"user_id": alice["id"], "team": "alpha", "kills": 5, "deaths": 1, "shots_fired": 12, "shots_hit": 7, "damage_dealt": 175, "is_winner": True},
            {"user_id": bob["id"], "team": "beta", "kills": 1, "deaths": 5, "shots_fired": 10, "shots_hit": 2, "damage_dealt": 50, "is_winner": False},
        ],
    }
    assert client.post(f"/api/v1/matches/{match_id}/finalize", json=finalize_payload, headers=auth_headers("tok_alice")).status_code == 403
    assert client.post(
        f"/api/v1/matches/{match_id}/events",
        json={"event_type": "elimination", "actor_user_id": alice["id"], "target_user_id": bob["id"]},
        headers=auth_headers("tok_alice"),
    ).status_code == 403

    # Dedicated server ingests discrete event and finalizes match
    ev_start = client.post(
        f"/api/v1/matches/{match_id}/events",
        json={"event_type": "match_started"},
        headers=server_headers(),
    )
    assert ev_start.status_code == 201

    # High-frequency tracking event types rejected by Pydantic Literal validation
    assert (
        client.post(
            f"/api/v1/matches/{match_id}/events",
            json={"event_type": "player_pose_tick", "event_payload": {"x": 1.0, "y": 1.2, "z": 3.0}},
            headers=server_headers(),
        ).status_code
        == 422
    )

    fin = client.post(f"/api/v1/matches/{match_id}/finalize", json=finalize_payload, headers=server_headers())
    assert fin.status_code == 200
    assert fin.json()["status"] == "completed"

    # Re-finalizing rejected
    assert client.post(f"/api/v1/matches/{match_id}/finalize", json=finalize_payload, headers=server_headers()).status_code == 409

    # Match history retrievable for Alice and Bob, empty for Charlie
    assert len(client.get("/api/v1/matches/history/me", headers=auth_headers("tok_alice")).json()) == 1
    assert len(client.get("/api/v1/matches/history/me", headers=auth_headers("tok_bob")).json()) == 1
    assert len(client.get("/api/v1/matches/history/me", headers=auth_headers("tok_charlie")).json()) == 0

    # Leaderboard orders Alice #1 above Bob
    lb = client.get("/api/v1/leaderboards", headers=auth_headers("tok_alice")).json()
    assert lb[0]["username"] == "AliceAce"
    assert lb[0]["total_wins"] == 1
    assert lb[0]["total_kills"] == 5

    # Achievements unlocked for Alice
    ach = client.get("/api/v1/achievements/me", headers=auth_headers("tok_alice")).json()
    unlocked_codes = {item["achievement"]["code"] for item in ach}
    assert {"FIRST_MATCH", "FIRST_ELIMINATION", "VICTORY_LAP"}.issubset(unlocked_codes)


def test_rate_limiter_and_log_redaction():
    limiter = SlidingWindowRateLimiter(max_requests=2, window_seconds=10)
    assert limiter.allow("10.0.0.1", now=0.0)[0] is True
    assert limiter.allow("10.0.0.1", now=1.0)[0] is True
    allowed, retry = limiter.allow("10.0.0.1", now=2.0)
    assert allowed is False
    assert retry >= 1

    formatter = JsonStructuredFormatter()
    record = logging.LogRecord("test", logging.INFO, __file__, 1, "check", (), None)
    record.authorization = "Bearer secret_jwt"
    record.request_id = "req_123"
    parsed = json.loads(formatter.format(record))
    assert parsed["authorization"] == "<redacted>"
    assert parsed["request_id"] == "req_123"


def test_alembic_migrations_upgrade_and_downgrade_create_all_10_tables(tmp_path):
    backend_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    mig_db = tmp_path / "migration_check.db"
    env = os.environ.copy()
    env["DATABASE_URL"] = f"sqlite:///{mig_db.as_posix()}"

    up = subprocess.run([sys.executable, "-m", "alembic", "upgrade", "head"], cwd=backend_dir, env=env, capture_output=True, text=True)
    assert up.returncode == 0, f"alembic upgrade failed: {up.stderr}"

    eng = create_engine(env["DATABASE_URL"])
    tables_after_up = set(inspect(eng).get_table_names())
    eng.dispose()
    assert EXPECTED_TABLES.issubset(tables_after_up)

    down = subprocess.run([sys.executable, "-m", "alembic", "downgrade", "base"], cwd=backend_dir, env=env, capture_output=True, text=True)
    assert down.returncode == 0, f"alembic downgrade failed: {down.stderr}"

    eng2 = create_engine(env["DATABASE_URL"])
    tables_after_down = set(inspect(eng2).get_table_names())
    eng2.dispose()
    assert EXPECTED_TABLES.isdisjoint(tables_after_down)


def test_game_modes_progression_weapon_unlocks_and_anti_tamper(client):
    alice = client.post("/api/v1/auth/register", json={"username": "ModeAlice"}, headers=auth_headers("tok_alice")).json()
    bob = client.post("/api/v1/auth/register", json={"username": "ModeBob"}, headers=auth_headers("tok_bob")).json()

    # Clients cannot award themselves arbitrary XP, level, or kills
    assert client.patch("/api/v1/profiles/me", json={"xp": 99999}, headers=auth_headers("tok_alice")).status_code == 422
    assert client.patch("/api/v1/profiles/me", json={"level": 50}, headers=auth_headers("tok_alice")).status_code == 422

    # Initial level 1 progression unlocks only level-1 weapon
    prog_before = client.get("/api/v1/profiles/me/progression", headers=auth_headers("tok_alice"))
    assert prog_before.status_code == 200
    assert prog_before.json()["level"] == 1
    assert "PHOTON_PULSE_MK1" in prog_before.json()["unlocked_weapon_codes"]
    assert "ION_LANCE_V2" not in prog_before.json()["unlocked_weapon_codes"]

    arena = client.post(
        "/api/v1/arenas",
        json={"name": "Zones Arena", "width_meters": 10.0, "length_meters": 10.0, "is_public": True},
        headers=auth_headers("tok_alice"),
    ).json()

    # All 4 initial game modes can be created
    created_matches = {}
    for idx, mode in enumerate(["free_for_all", "team_deathmatch", "capture_the_zone", "survival"]):
        res = client.post(
            "/api/v1/matches",
            json={
                "arena_id": arena["id"],
                "room_code": f"MOD{idx}00",
                "game_mode": mode,
                "duration_seconds": 180,
                "target_score": 25,
                "max_players": 4,
            },
            headers=auth_headers("tok_alice"),
        )
        assert res.status_code == 201
        assert res.json()["game_mode"] == mode
        created_matches[mode] = res.json()["id"]

    ctz_id = created_matches["capture_the_zone"]
    client.post(f"/api/v1/matches/{ctz_id}/participants", json={"team": "beta"}, headers=auth_headers("tok_bob"))

    # Server finalizes Capture The Zone match -> authoritative XP/level/weapon unlocks/ZONE_MASTER achievement
    fin = client.post(
        f"/api/v1/matches/{ctz_id}/finalize",
        json={
            "status": "completed",
            "winner_user_id": alice["id"],
            "participants": [
                {"user_id": alice["id"], "team": "alpha", "kills": 4, "deaths": 1, "score": 24, "zone_captures": 2, "shots_fired": 10, "shots_hit": 6, "damage_dealt": 120, "is_winner": True},
                {"user_id": bob["id"], "team": "beta", "kills": 1, "deaths": 4, "score": 5, "zone_captures": 0, "shots_fired": 8, "shots_hit": 2, "damage_dealt": 40, "is_winner": False},
            ],
        },
        headers=server_headers(),
    )
    assert fin.status_code == 200

    prog_after = client.get("/api/v1/profiles/me/progression", headers=auth_headers("tok_alice")).json()
    # Match XP: 50 + 4*25 + 2*35 + 100 = 320, plus FIRST_MATCH(100) + FIRST_ELIMINATION(150) + ZONE_MASTER(200) + VICTORY_LAP(300) = 1070 XP => Level 4
    assert prog_after["xp"] == 1070
    assert prog_after["level"] == 4
    assert {"PHOTON_PULSE_MK1", "NOVA_CARBINE_X", "ION_LANCE_V2"}.issubset(set(prog_after["unlocked_weapon_codes"]))

    ach = client.get("/api/v1/achievements/me", headers=auth_headers("tok_alice")).json()
    assert "ZONE_MASTER" in {item["achievement"]["code"] for item in ach}


def test_restricted_match_security_audit_and_admin_review(client):
    from sqlalchemy import select
    from app.db.models import User

    alice = client.post("/api/v1/auth/register", json={"username": "SecAlice"}, headers=auth_headers("tok_alice")).json()
    client.post("/api/v1/auth/register", json={"username": "SecBob"}, headers=auth_headers("tok_bob"))
    charlie = client.post("/api/v1/auth/register", json={"username": "SecAdmin"}, headers=auth_headers("tok_charlie")).json()

    arena = client.post(
        "/api/v1/arenas",
        json={"name": "Secure Lab", "width_meters": 10.0, "length_meters": 10.0, "is_public": True},
        headers=auth_headers("tok_alice"),
    ).json()

    # Restricted match requires room_code for non-owners
    match_res = client.post(
        "/api/v1/matches",
        json={"arena_id": arena["id"], "room_code": "PRIV99", "is_restricted": True, "max_players": 4},
        headers=auth_headers("tok_alice"),
    )
    assert match_res.status_code == 201
    match_id = match_res.json()["id"]
    assert match_res.json()["is_restricted"] is True

    # Unauthorized join attempts (missing or wrong room code) are rejected and logged
    assert client.post(f"/api/v1/matches/{match_id}/participants", json={"team": "beta"}, headers=auth_headers("tok_bob")).status_code == 403
    assert client.post(f"/api/v1/matches/{match_id}/participants", json={"team": "beta", "room_code": "WRONG1"}, headers=auth_headers("tok_bob")).status_code == 403
    assert client.post(f"/api/v1/matches/{match_id}/participants", json={"team": "beta", "room_code": "priv99"}, headers=auth_headers("tok_bob")).status_code == 201

    # Clients MUST NOT ingest or read security audit logs
    assert client.post(
        "/api/v1/security/events",
        json={"event_type": "forged_damage_attempt", "severity": "critical"},
        headers=auth_headers("tok_alice"),
    ).status_code == 403
    assert client.get("/api/v1/security/events", headers=auth_headers("tok_alice")).status_code == 403

    # High-frequency raw pose streams are rejected from security_events
    assert client.post(
        "/api/v1/security/events",
        json={
            "match_id": match_id,
            "user_id": alice["id"],
            "event_type": "impossible_pose_jump",
            "details": {"pose_samples": [{"x": 1.0, "y": 1.2, "z": 3.0}]},
        },
        headers=server_headers(),
    ).status_code == 422

    # Dedicated server logs discrete security events
    ev_res = client.post(
        "/api/v1/security/events",
        json={
            "match_id": match_id,
            "user_id": alice["id"],
            "event_type": "impossible_pose_jump",
            "severity": "high",
            "tracking_confidence": 0.91,
            "recommended_action": "flag_for_admin_review",
            "details": {"jump_meters": 4.2},
        },
        headers=server_headers(),
    )
    assert ev_res.status_code == 201
    ev_id = ev_res.json()["id"]
    assert ev_res.json()["review_status"] == "open"

    # Promote Charlie to admin strictly via isolated test DB (never via client API)
    with client.app.state.test_session_maker() as db:
        user_row = db.scalar(select(User).where(User.firebase_uid == "fb_uid_charlie"))
        user_row.is_admin = True
        db.commit()

    # Admin lists all security events (2 unauthorized_join_attempt + 1 impossible_pose_jump)
    events = client.get("/api/v1/security/events", params={"match_id": match_id}, headers=auth_headers("tok_charlie"))
    assert events.status_code == 200
    assert len(events.json()) == 3
    assert any(e["event_type"] == "unauthorized_join_attempt" for e in events.json())

    # Admin dismisses noisy AR tracking alert as false positive
    reviewed = client.post(
        f"/api/v1/security/events/{ev_id}/review",
        json={"review_status": "dismissed_false_positive", "review_notes": "Confirmed ARCore relocalization jump near glass wall."},
        headers=auth_headers("tok_charlie"),
    )
    assert reviewed.status_code == 200
    assert reviewed.json()["review_status"] == "dismissed_false_positive"
    assert reviewed.json()["reviewed_by_user_id"] == charlie["id"]
    assert reviewed.json()["reviewed_at"] is not None


def test_security_suite_invalid_auth_tampered_payloads_and_simultaneous_joins(client):
    alice = client.post("/api/v1/auth/register", json={"username": "RelAlice"}, headers=auth_headers("tok_alice")).json()
    client.post("/api/v1/auth/register", json={"username": "RelBob"}, headers=auth_headers("tok_bob"))
    client.post("/api/v1/auth/register", json={"username": "RelChar"}, headers=auth_headers("tok_charlie"))

    # Invalid authentication rejected
    assert client.get("/api/v1/profiles/me/progression", headers=auth_headers("expired_or_forged")).status_code == 401
    assert client.post("/api/v1/matches", json={}, headers={"X-Server-API-Key": "wrong"}).status_code == 401

    # Tampered extra payload fields rejected
    assert client.patch("/api/v1/profiles/me", json={"xp": 9999, "is_admin": True}, headers=auth_headers("tok_alice")).status_code == 422

    # Max players = 2 capacity check when 3rd player attempts simultaneous join
    arena = client.post(
        "/api/v1/arenas",
        json={"name": "Capacity Arena", "width_meters": 10.0, "length_meters": 10.0, "is_public": True},
        headers=auth_headers("tok_alice"),
    ).json()
    match_id = client.post(
        "/api/v1/matches",
        json={"arena_id": arena["id"], "room_code": "CAP002", "max_players": 2},
        headers=auth_headers("tok_alice"),
    ).json()["id"]

    assert client.post(f"/api/v1/matches/{match_id}/participants", json={"team": "beta"}, headers=auth_headers("tok_bob")).status_code == 201
    assert client.post(f"/api/v1/matches/{match_id}/participants", json={"team": "alpha"}, headers=auth_headers("tok_charlie")).status_code == 409

    # Server ingestion validates event schema & rejects client token
    assert client.post(
        "/api/v1/security/events",
        json={"match_id": match_id, "user_id": alice["id"], "event_type": "forged_damage_attempt", "severity": "critical"},
        headers=auth_headers("tok_alice"),
    ).status_code == 403
    assert client.post(
        "/api/v1/security/events",
        json={"match_id": match_id, "user_id": alice["id"], "event_type": "forged_damage_attempt", "severity": "critical"},
        headers=server_headers(),
    ).status_code == 201



