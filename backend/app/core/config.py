from functools import lru_cache

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    """Application settings loaded strictly from environment variables / .env file."""

    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )

    app_env: str = "development"
    app_name: str = "Project Photon API"
    api_v1_prefix: str = "/api/v1"
    log_level: str = "INFO"

    database_url: str = "postgresql+psycopg://photon:photon@localhost:5432/project_photon"

    firebase_credentials_path: str = ""
    firebase_project_id: str = ""

    # Secret shared exclusively with authoritative dedicated Unity game server builds.
    dedicated_server_api_key: str = ""

    cors_allowed_origins: str = "http://localhost:3000"
    rate_limit_requests_per_window: int = 120
    rate_limit_window_seconds: int = 60
    enable_docs: bool = True

    @property
    def cors_origins_list(self) -> list[str]:
        return [o.strip() for o in self.cors_allowed_origins.split(",") if o.strip()]


@lru_cache
def get_settings() -> Settings:
    return Settings()
