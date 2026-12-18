from fastapi import APIRouter

from app.api.v1 import achievements, arenas, auth, health, leaderboards, matches, profiles, security, weapons

api_v1_router = APIRouter()
api_v1_router.include_router(health.router)
api_v1_router.include_router(auth.router)
api_v1_router.include_router(profiles.router)
api_v1_router.include_router(arenas.router)
api_v1_router.include_router(weapons.router)
api_v1_router.include_router(matches.router)
api_v1_router.include_router(leaderboards.router)
api_v1_router.include_router(achievements.router)
api_v1_router.include_router(security.router)
