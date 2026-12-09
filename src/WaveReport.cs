using System;
using System.Runtime.Serialization;

namespace Qingxi
{
    [DataContract]
    sealed class WaveBattleReport
    {
        [DataMember] public bool Completed, Cleared, Partial;
        [DataMember] public float Started, Duration;
        [DataMember] public int StartingHallHp, EndingHallHp, Defeated, Recovered, Lost;
        [DataMember] public int[] HallDamage = new int[Battle.Entrances.Length + 1];
        [DataMember] public Role? FatalRole;
        [DataMember] public int FatalOrigin;
        [DataMember] readonly int defeatedAtStart, recoveredAtStart, lostAtStart;

        public WaveBattleReport(Battle battle, bool partial)
        {
            Partial = partial;
            Started = battle.Elapsed;
            StartingHallHp = battle.Hall.Hp;
            defeatedAtStart = battle.Defeated;
            recoveredAtStart = battle.Recovered;
            lostAtStart = battle.LostUnits;
        }

        public void HallHit(Unit attacker, int damage, bool fatal)
        {
            int origin = attacker.RaidOrigin;
            if (origin < 0 || origin >= HallDamage.Length) origin = 0;
            HallDamage[origin] += damage;
            if (!fatal || FatalRole.HasValue) return;
            FatalRole = attacker.Role;
            FatalOrigin = origin;
        }

        public void Finish(Battle battle, bool cleared)
        {
            Completed = true;
            Cleared = cleared;
            Duration = Math.Max(0, battle.Elapsed - Started);
            EndingHallHp = battle.Hall.Hp;
            Defeated = battle.Defeated - defeatedAtStart;
            Recovered = battle.Recovered - recoveredAtStart;
            Lost = battle.LostUnits - lostAtStart;
        }
    }

    partial class Battle
    {
        public const int ReportedWave = 7;
        public WaveBattleReport WaveSevenReport { get; private set; }

        public static int WaveEnemyCount(int wave) { return 6 + wave * 2 + (wave == FinalWave ? 3 : 0); }

        public static int WaveSpawnEntrance(int wave, int index)
        {
            int main = Math.Max(0, wave - 1) % Entrances.Length;
            return wave >= 6 && index % 3 == 2 ? (main + 1) % Entrances.Length : main;
        }

        public static Role WaveEnemyRole(int wave, int index)
        {
            if (wave >= 5 && index % 6 == 5) return Role.Siege;
            if (wave >= 3 && index % (wave >= 7 ? 3 : 5) == 1) return Role.Brute;
            return wave >= 2 && index % 4 == 2 ? Role.Skirmisher : Role.Raider;
        }

        void FinishWaveSeven(bool cleared)
        {
            if (Phase == Phase.Raid && Wave == ReportedWave && WaveSevenReport != null)
                WaveSevenReport.Finish(this, cleared);
        }
    }
}
