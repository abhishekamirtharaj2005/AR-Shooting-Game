using System.Collections.Generic;
using NUnit.Framework;
using ProjectPhoton.Core.Modes;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone7ModesCoreTests
    {
        [Test]
        public void FreeForAll_StartsTracksScoreAndEndsAtScoreLimit()
        {
            var cfg = GameModeConfig.CreateDefault(GameModeType.FreeForAll);
            cfg.ScoreLimit = 2;

            var match = new MatchControllerCore();
            match.CreateMatch("m_ffa", "FFA111", cfg);
            match.RegisterPlayer("p1");
            match.RegisterPlayer("p2");

            Assert.IsTrue(match.TryStartMatch());
            Assert.AreEqual(MatchPhase.Active, match.Phase);
            Assert.IsTrue(match.ShouldRespawnPlayer("p2"));

            match.RecordElimination("p1", "p2", 1.0);
            Assert.AreEqual(MatchPhase.Active, match.Phase);

            match.RecordElimination("p1", "p2", 2.0);
            Assert.AreEqual(MatchPhase.PostMatch, match.Phase);
            Assert.AreEqual(VictoryReason.ScoreLimitReached, match.FinalResults.Reason);
            Assert.AreEqual("p1", match.FinalResults.WinnerPlayerId);
            Assert.AreEqual(ProgressionCalculator.ComputeMatchXpReward(2, 0, true, true), match.FinalResults.XpAwards["p1"]);
        }

        [Test]
        public void TeamDeathmatch_BalancesTeams_AndEnforcesTimerVictory()
        {
            var cfg = GameModeConfig.CreateDefault(GameModeType.TeamDeathmatch);
            cfg.MatchDurationSeconds = 10f;
            cfg.ScoreLimit = 50;

            var match = new MatchControllerCore();
            match.CreateMatch("m_tdm", "TDM222", cfg);
            ModePlayerStats p1 = match.RegisterPlayer("p1");
            ModePlayerStats p2 = match.RegisterPlayer("p2");
            Assert.AreNotEqual(p1.Team, p2.Team);

            Assert.IsTrue(match.TryStartMatch());
            match.RecordElimination("p2", "p1", 1.0);

            match.Tick(5.0f, 5.0);
            Assert.AreEqual(5.0f, match.RemainingSeconds, 0.01f);
            Assert.AreEqual(MatchPhase.Active, match.Phase);

            match.Tick(5.5f, 10.5);
            Assert.AreEqual(MatchPhase.PostMatch, match.Phase);
            Assert.AreEqual(VictoryReason.TimeLimitExpired, match.FinalResults.Reason);
            Assert.AreEqual(p2.Team, match.FinalResults.WinnerTeam);
        }

        [Test]
        public void CaptureTheZone_CapturesWhenUncontested_FreezesWhenContested_AndScoresHoldPoints()
        {
            var cfg = GameModeConfig.CreateDefault(GameModeType.CaptureTheZone);
            cfg.ZoneCenterArena = Vec3.Zero;
            cfg.ZoneRadiusMeters = 3.0f;
            cfg.ZoneCaptureTimeSeconds = 2.0f;
            cfg.ZoneHoldPointsPerSecond = 5.0f;
            cfg.ScoreLimit = 10;

            var match = new MatchControllerCore();
            match.CreateMatch("m_ctz", "CTZ333", cfg);
            match.RegisterPlayer("alpha1");
            match.RegisterPlayer("beta1");
            Assert.IsTrue(match.TryStartMatch());

            // Contested: both Alpha and Beta inside zone -> capture progress stays 0
            var bothInside = new Dictionary<string, Vec3>
            {
                ["alpha1"] = new Vec3(0.5f, 1f, 0f),
                ["beta1"] = new Vec3(-0.5f, 1f, 0f)
            };
            match.Tick(2.0f, 2.0, bothInside);
            Assert.IsTrue(match.ActiveRule.CurrentZoneState.IsContested);
            Assert.AreEqual(PlayerTeam.None, match.ActiveRule.CurrentZoneState.OwnerTeam);

            // Alpha holds alone for 2.0s -> captures zone!
            var alphaAlone = new Dictionary<string, Vec3>
            {
                ["alpha1"] = new Vec3(0.5f, 1f, 0f),
                ["beta1"] = new Vec3(8.0f, 1f, 0f)
            };
            match.Tick(2.0f, 4.0, alphaAlone);
            Assert.AreEqual(PlayerTeam.Alpha, match.ActiveRule.CurrentZoneState.OwnerTeam);

            // Alpha holds for 2.1s more at 5 pts/sec -> hits ScoreLimit (10) -> victory!
            match.Tick(2.1f, 6.1, alphaAlone);
            Assert.AreEqual(MatchPhase.PostMatch, match.Phase);
            Assert.AreEqual(VictoryReason.ScoreLimitReached, match.FinalResults.Reason);
            Assert.AreEqual(PlayerTeam.Alpha, match.FinalResults.WinnerTeam);
        }

        [Test]
        public void Survival_DisablesRespawnWhenLivesDepleted_AndDeclaresLastStanding()
        {
            var cfg = GameModeConfig.CreateDefault(GameModeType.Survival);
            cfg.LivesPerPlayer = 2;

            var match = new MatchControllerCore();
            match.CreateMatch("m_srv", "SRV444", cfg);
            match.RegisterPlayer("p1");
            match.RegisterPlayer("p2");
            Assert.IsTrue(match.TryStartMatch());

            match.RecordElimination("p1", "p2", 1.0);
            Assert.IsTrue(match.ShouldRespawnPlayer("p2")); // 1 life remaining
            match.MarkPlayerRespawned("p2");

            match.RecordElimination("p1", "p2", 5.0);
            Assert.IsFalse(match.ShouldRespawnPlayer("p2")); // 0 lives remaining
            Assert.AreEqual(MatchPhase.PostMatch, match.Phase);
            Assert.AreEqual(VictoryReason.LastPlayerStanding, match.FinalResults.Reason);
            Assert.AreEqual("p1", match.FinalResults.WinnerPlayerId);
        }

        [Test]
        public void ProgressionCalculator_MatchesBackendFormula_AndGatesWeaponUnlocks()
        {
            Assert.AreEqual(1, ProgressionCalculator.ComputeLevelForXp(0));
            Assert.AreEqual(2, ProgressionCalculator.ComputeLevelForXp(100));
            Assert.AreEqual(3, ProgressionCalculator.ComputeLevelForXp(400));
            Assert.AreEqual(400, ProgressionCalculator.XpRequiredForLevel(3));

            Assert.IsTrue(ProgressionCalculator.IsWeaponUnlocked(1, 1));
            Assert.IsFalse(ProgressionCalculator.IsWeaponUnlocked(1, 2));
            Assert.IsTrue(ProgressionCalculator.IsWeaponUnlocked(3, 3));

            // 50 completion + 5*25 kills + 2*35 captures + 100 win = 345
            Assert.AreEqual(345, ProgressionCalculator.ComputeMatchXpReward(kills: 5, zoneCaptures: 2, isWinner: true, matchCompleted: true));
        }
    }
}
