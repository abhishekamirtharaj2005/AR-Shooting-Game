from sqlalchemy import select
from sqlalchemy.orm import Session

from app.db.models import Achievement, Weapon

DEFAULT_WEAPONS = [
    {
        "weapon_code": "PHOTON_PULSE_MK1",
        "display_name": "PHOTON PULSE MK-I",
        "base_damage": 25,
        "headshot_multiplier": 1.5,
        "limb_multiplier": 0.75,
        "magazine_size": 12,
        "fire_cooldown_seconds": 0.20,
        "reload_duration_seconds": 1.50,
        "max_range_meters": 35.0,
        "beam_duration_seconds": 0.12,
        "beam_color_hex": "#0CE0FF",
        "allow_auto_fire": False,
        "unlock_level": 1,
    },
    {
        "weapon_code": "ION_LANCE_V2",
        "display_name": "ION LANCE V2",
        "base_damage": 45,
        "headshot_multiplier": 1.75,
        "limb_multiplier": 0.75,
        "magazine_size": 6,
        "fire_cooldown_seconds": 0.65,
        "reload_duration_seconds": 2.10,
        "max_range_meters": 55.0,
        "beam_duration_seconds": 0.18,
        "beam_color_hex": "#FF623D",
        "allow_auto_fire": False,
        "unlock_level": 3,
    },
    {
        "weapon_code": "NOVA_CARBINE_X",
        "display_name": "NOVA CARBINE X",
        "base_damage": 15,
        "headshot_multiplier": 1.4,
        "limb_multiplier": 0.8,
        "magazine_size": 24,
        "fire_cooldown_seconds": 0.10,
        "reload_duration_seconds": 1.75,
        "max_range_meters": 25.0,
        "beam_duration_seconds": 0.08,
        "beam_color_hex": "#48FF9E",
        "allow_auto_fire": True,
        "unlock_level": 2,
    },
]

DEFAULT_ACHIEVEMENTS = [
    {
        "code": "FIRST_MATCH",
        "title": "Arena Initiate",
        "description": "Complete your first Project Photon AR match.",
        "xp_reward": 100,
    },
    {
        "code": "FIRST_ELIMINATION",
        "title": "First Tag",
        "description": "Score your first virtual laser-tag elimination.",
        "xp_reward": 150,
    },
    {
        "code": "VICTORY_LAP",
        "title": "Photon Champion",
        "description": "Win a completed multiplayer match.",
        "xp_reward": 300,
    },
    {
        "code": "ZONE_MASTER",
        "title": "Zone Vanguard",
        "description": "Capture a control zone in Capture The Zone.",
        "xp_reward": 200,
    },
]


def seed_defaults(db: Session) -> None:
    """Idempotently inserts default laser-tag weapons and starter achievements."""
    for item in DEFAULT_WEAPONS:
        exists = db.scalar(select(Weapon).where(Weapon.weapon_code == item["weapon_code"]))
        if exists is None:
            db.add(Weapon(**item))

    for ach in DEFAULT_ACHIEVEMENTS:
        exists = db.scalar(select(Achievement).where(Achievement.code == ach["code"]))
        if exists is None:
            db.add(Achievement(**ach))

    db.commit()
