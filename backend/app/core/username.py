import re

USERNAME_REGEX = re.compile(r"^[a-zA-Z0-9_]{3,24}$")

RESERVED_USERNAMES = frozenset(
    {
        "admin",
        "administrator",
        "root",
        "system",
        "photon",
        "projectphoton",
        "moderator",
        "mod",
        "server",
        "support",
        "official",
        "staff",
        "null",
        "undefined",
    }
)


def validate_username(raw_username: str) -> tuple[str, str]:
    """Validates and normalizes a player username.

    Returns (display_username, normalized_lowercase_username).
    Raises ValueError if invalid.
    """
    cleaned = raw_username.strip()
    if not USERNAME_REGEX.match(cleaned):
        raise ValueError("Username must be 3-24 characters using only letters, digits, or underscores.")

    if cleaned.startswith("_") or cleaned.endswith("_"):
        raise ValueError("Username cannot start or end with an underscore.")

    if "__" in cleaned:
        raise ValueError("Username cannot contain consecutive underscores.")

    normalized = cleaned.lower()
    if normalized in RESERVED_USERNAMES:
        raise ValueError("That username is reserved.")

    return cleaned, normalized
