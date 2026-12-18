import math


def compute_level_for_xp(total_xp: int) -> int:
    """Authoritative level progression formula (matches Unity ProgressionCalculator 1-to-1)."""
    if total_xp <= 0:
        return 1
    return 1 + int(math.floor(math.sqrt(total_xp / 100.0)))


def xp_required_for_level(level: int) -> int:
    if level <= 1:
        return 0
    n = level - 1
    return 100 * n * n


def compute_match_xp_reward(kills: int, zone_captures: int, is_winner: bool, completed: bool) -> int:
    """Authoritative server/backend XP reward calculation."""
    xp = 50 if completed else 0
    xp += max(0, kills) * 25
    xp += max(0, zone_captures) * 35
    if is_winner:
        xp += 100
    return xp
