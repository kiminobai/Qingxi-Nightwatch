using System;
using System.Collections.Generic;
using System.Drawing;

namespace Qingxi
{
    sealed class Battlefield
    {
        public static readonly Battlefield[] Stages = {
            new Battlefield("青溪村", Battle.FinalWave, new PointF(470,310), new PointF(478,438),
                Battle.Entrances, Battle.EntranceNames, new int[] { 176, 484, 720 }, new RectangleF[0], new PointF[0]),
            new Battlefield("双桥渡口", 5, new PointF(468,456), new PointF(502,574),
                new[] { new PointF(1641,254), new PointF(1652,716), new PointF(1264,941) },
                new[] { "北桥东岸", "南桥东岸", "下游驿道" }, new int[] { 272, 688 }, new RectangleF[0],
                new[] { new PointF(830,272), new PointF(830,688) }),
            new Battlefield("断脊山口", 6, new PointF(493,475), new PointF(511,587),
                new[] { new PointF(1638,228), new PointF(1638,717), new PointF(1193,20) },
                new[] { "北侧谷道", "南侧谷道", "北岭驿站" }, new int[0],
                new[] { new RectangleF(798,-24,279,226), new RectangleF(825,332,300,281), new RectangleF(789,747,312,243) },
                new[] { new PointF(950,272), new PointF(961,672) })
        };

        public readonly string Name;
        public readonly int Waves;
        public readonly PointF Hall, Clinic;
        public readonly PointF[] Entrances, Passes;
        public readonly string[] EntranceNames;
        public readonly int[] Bridges;
        public readonly RectangleF[] Ridges;

        Battlefield(string name, int waves, PointF hall, PointF clinic, PointF[] entrances,
            string[] entranceNames, int[] bridges, RectangleF[] ridges, PointF[] passes)
        {
            Name = name;
            Waves = waves;
            Hall = hall;
            Clinic = clinic;
            Entrances = entrances;
            EntranceNames = entranceNames;
            Bridges = bridges;
            Ridges = ridges;
            Passes = passes;
        }

        public bool Classic { get { return this == Stages[0]; } }
        public bool HasRiver { get { return Bridges.Length > 0; } }
        public string PassName(int index) { return (index == 0 ? "北" : "南") + (HasRiver ? "桥" : "山口"); }
        public float RiverCenter(float y) { return Classic ? Battle.RiverX(y) : 830 + 27 * (float)Math.Sin((y - 272) * Math.PI / 416); }

        public bool IsBridge(float y)
        {
            if (Classic) return Battle.Bridge(y);
            foreach (int center in Bridges)
                if (Math.Abs(y - center) < 30) return true;
            return false;
        }

        public bool Blocks(PointF point)
        {
            if (HasRiver && (Classic ? point.X > 85 && point.X < 275 : point.X > 755 && point.X < 905) &&
                Math.Abs(point.X - RiverCenter(point.Y)) < 46 && !IsBridge(point.Y)) return true;
            foreach (RectangleF ridge in Ridges)
                if (ridge.Contains(point)) return true;
            return false;
        }
    }

    partial class Battle
    {
        public int StageIndex { get; private set; }
        public Battlefield Field { get { return Battlefield.Stages[StageIndex]; } }
        public bool HasNextStage { get { return StageIndex + 1 < Battlefield.Stages.Length; } }
        public int StageWaves { get { return Field.Waves; } }

        public bool SplitAttack(int wave) { return wave >= (StageIndex == 0 ? 6 : StageIndex == 1 ? 3 : 2); }

        public int RaidEntrance(int wave, int index)
        {
            if (StageIndex == 0) return WaveSpawnEntrance(wave, index);
            int lane = wave == StageWaves ? 0 : Math.Max(0, wave - 1) % Field.Entrances.Length;
            if (!SplitAttack(wave) || index % 3 != 2) return lane;
            return lane == 2 ? (Field.HasRiver ? 0 : 1) : 1 - lane;
        }

        void SetUpOutpost(Battle previous)
        {
            Countdown = 80;
            Age = StageIndex == 1 ? Era.Workshop : Era.Industrial;
            if (previous != null && previous.Age > Age) Age = previous.Age;
            if (previous != null)
            {
                Array.Copy(previous.technologies, technologies, technologies.Length);
                serial = previous.serial;
            }
            for (int age = 1; age <= (int)Age; age++) technologies[(int)Tech.Workshop + age - 1] = true;
            if (previous != null && previous.Researching.HasValue && !HasTech(previous.Researching.Value))
            {
                Researching = previous.Researching;
                ResearchProgress = previous.ResearchProgress;
            }
            for (int i = 0; i < Bank.Length; i++)
                Bank[i] = previous == null ? 190 : Math.Max(170, Math.Min(BaseStorage, previous.Bank[i] + 80));

            bool crossing = Field.HasRiver;
            AddDeposit(Resource.Wood, 311, 226, 440, 30);
            AddDeposit(Resource.Stone, 351, 708, crossing ? 310 : 230, 25);
            AddDeposit(Resource.Food, crossing ? 641 : 298, crossing ? 631 : 529, 390, 28);
            AddDeposit(Resource.Wood, crossing ? 665 : 696, crossing ? 126 : 172, 400, 30);
            AddDeposit(Resource.Food, 633, 351, 350, 27);
            AddDeposit(Resource.Stone, crossing ? 1257 : 1179, crossing ? 319 : 426, 620, 26);
            AddDeposit(Resource.Wood, 1392, crossing ? 584 : 208, 490, 31);
            AddDeposit(Resource.Food, 1241, 810, 520, 28);
            RebuildNav();

            var positions = new List<PointF>();
            for (int y = 96; y < Height - 70; y += 23)
                for (int x = 105; x < 754; x += 23)
                {
                    var point = new PointF(x, y);
                    if (!Obstacle(point)) positions.Add(point);
                }
            positions.Sort((a,b) => DistanceSquared(a, Hall.Pos).CompareTo(DistanceSquared(b, Hall.Pos)));

            if (previous != null)
                foreach (Unit old in previous.Units)
                {
                    if (old.Enemy || old.Dead) continue;
                    Unit unit = AddUnit(old.Role, positions[Units.Count % positions.Count]);
                    unit.Id = old.Id;
                    unit.Level = old.Level;
                    unit.Experience = old.Experience;
                    unit.Weapon = old.Weapon;
                    unit.Armor = old.Armor;
                    unit.Automation = old.Automation;
                    ApplyUpgrades(unit, true);
                }
            ReinforceOutpost(Role.Worker, 3, positions);
            ReinforceOutpost(Role.Guard, 3, positions);
            ReinforceOutpost(Role.Archer, 2, positions);
            ReinforceOutpost(Role.Medic, 1, positions);
            Record("抵达" + Field.Name + "，守军已休整。");
            Record("敌军将在 80 秒后抵达。");
        }

        void ReinforceOutpost(Role role, int minimum, List<PointF> positions)
        {
            int count = Units.FindAll(unit => unit.Role == role).Count;
            for (int i = count; i < minimum; i++) AddUnit(role, positions[Units.Count % positions.Count]);
        }
    }
}
