using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Serialization;

namespace Qingxi
{
    enum AiDifficulty { Off, Easy, Normal, Hard }

    [DataContract]
    sealed class ArenaSettings
    {
        public static readonly string[] Names = { "青溪守军", "赤水先锋", "渡口卫队", "断岭军团" };
        public static readonly string[] Openings = { "额外医护兵", "多两名刀盾兵", "多两名弩手", "多两名长矛兵" };
        public static readonly string[] Difficulties = { "关闭", "简单", "普通", "困难" };
        public static readonly string[] TeamNames = { "独立", "1 队", "2 队", "3 队", "4 队" };
        public static readonly int[] Colors = { 0x75ce9f, 0xf27c68, 0x77b6f2, 0xdca8ee };
        public const int Slots = 4;

        [DataMember] public int Player;
        [DataMember] public AiDifficulty[] Opponents = { AiDifficulty.Off, AiDifficulty.Normal, AiDifficulty.Normal, AiDifficulty.Off };
        [DataMember(EmitDefaultValue = false)] public int[] Teams = new int[Slots];

        public int AiCount
        {
            get { return Array.FindAll(Opponents, level => level != AiDifficulty.Off).Length; }
        }

        public int HostileAiCount
        {
            get
            {
                int count = 0;
                for (int slot = 0; slot < Slots; slot++)
                    if (Opponents[slot] != AiDifficulty.Off && AreHostile(Player, slot)) count++;
                return count;
            }
        }

        public int Team(int slot) { return Teams == null ? 0 : Teams[slot]; }

        public bool AreHostile(int first, int second)
        {
            int team = Team(first);
            return first != second && (team == 0 || team != Team(second));
        }

        public void SetUpTwoVsTwo()
        {
            // Pair the north and south starts on the player's bank.
            Teams = new int[Slots];
            for (int slot = 0; slot < Slots; slot++)
            {
                Teams[slot] = slot % 2 == Player % 2 ? 1 : 2;
                if (slot != Player && Opponents[slot] == AiDifficulty.Off) Opponents[slot] = AiDifficulty.Normal;
            }
        }

        public ArenaSettings Copy()
        {
            return new ArenaSettings
            {
                Player = Player,
                Opponents = (AiDifficulty[])Opponents.Clone(),
                Teams = Teams == null ? new int[Slots] : (int[])Teams.Clone()
            };
        }
    }

    [DataContract]
    sealed class ArenaMatch
    {
        [DataMember] public ArenaSettings Settings;
        [DataMember] public RivalBase[] Rivals = new RivalBase[ArenaSettings.Slots];
        [DataMember(EmitDefaultValue = false)] public bool PlayerEliminated;
    }

    partial class Battle
    {
        static readonly Role[] FactionBonus = { Role.Medic, Role.Guard, Role.Crossbowman, Role.Pikeman };
        public ArenaMatch Arena { get; private set; }
        public bool PlayerEliminated { get { return Arena != null && Arena.PlayerEliminated; } }

        int ArenaFaction(int side) { return side == 0 ? Arena.Settings.Player : side - 1; }

        public bool AreHostile(int firstSide, int secondSide)
        {
            return firstSide != secondSide && (Arena == null ||
                Arena.Settings.AreHostile(ArenaFaction(firstSide), ArenaFaction(secondSide)));
        }

        void SetUpArena()
        {
            ArenaSettings settings = Arena.Settings;
            Countdown = 52;
            Age = Era.Workshop;
            technologies[(int)Tech.Workshop] = true;
            Bank[0] = 215; Bank[1] = 145; Bank[2] = 178;
            int playerFront = settings.Player % 2 == 0 ? 1 : -1;
            AddBuilding(BuildingType.Barracks, Plus(Hall.Pos, -104 * playerFront, -102), true);
            if (Field.Classic) AddClassicDeposits();
            else AddOutpostDeposits();

            for (int slot = 0; slot < ArenaSettings.Slots; slot++)
            {
                PointF start = Field.FactionStarts[slot];
                if (slot > 0)
                {
                    AddDeposit(Resource.Wood, (int)start.X + 192, (int)start.Y - 190, 550, 33);
                    AddDeposit(Resource.Stone, (int)start.X + 238, (int)start.Y + 40, 475, 26);
                    AddDeposit(Resource.Food, (int)start.X + 120, (int)start.Y + 196, 490, 29);
                }
                AiDifficulty difficulty = settings.Opponents[slot];
                if (difficulty == AiDifficulty.Off) continue;
                int front = slot % 2 == 0 ? 1 : -1;
                int side = slot + 1;
                Arena.Rivals[slot] = new RivalBase
                {
                    Headquarters = AddArenaBuilding(BuildingType.Hall, start, 1000 + (int)difficulty * 105, side),
                    Warehouse = AddArenaBuilding(BuildingType.Warehouse, Plus(start, -105 * front, 92), 405, side),
                    Barracks = AddArenaBuilding(BuildingType.Barracks, Plus(start, -104 * front, -102), 530, side),
                    Supply = 55 + (int)difficulty * 15, NextTraining = 5 + slot, NextRaid = 59 + slot * 3
                };
                AddArenaBuilding(BuildingType.Tower, Plus(start, 133 * front, -78), 260, side);
                if (difficulty != AiDifficulty.Easy)
                    AddArenaBuilding(BuildingType.Tower, Plus(start, 128 * front, 78), 260, side);
            }

            AddDeposit(Resource.Stone, 1430, 889, 690, 27);
            AddDeposit(Resource.Food, 1441, 1344, 560, 30);
            AddDeposit(Resource.Wood, 680, 1380, 590, 35);
            RebuildNav();
            Role[] opening = { Role.Worker, Role.Worker, Role.Worker, Role.Worker, Role.Worker,
                Role.Guard, Role.Guard, Role.Pikeman, Role.Pikeman, Role.Archer, Role.Archer, Role.Crossbowman, Role.Medic };
            for (int i = 0; i < opening.Length; i++)
                AddSkirmishAlly(opening[i], (56 + i / 5 * 23) * playerFront, -69 + (i % 5) * 34);
            Role bonus = FactionBonus[settings.Player];
            AddSkirmishAlly(bonus, 137 * playerFront, -12);
            if (bonus != Role.Medic) AddSkirmishAlly(bonus, 137 * playerFront, 25);
            for (int slot = 0; slot < Arena.Rivals.Length; slot++)
            {
                if (Arena.Rivals[slot] == null) continue;
                int guards = 4 + (int)settings.Opponents[slot];
                for (int i = 0; i < guards; i++)
                    PostArenaUnit(slot, ArenaRole(slot, i), WalkableGoal(ArenaPost(slot, i)));
            }
            Record(ArenaSettings.Names[settings.Player] + "进入" + Field.Name + " · " + (settings.AiCount + 1) + " 个参战阵营。");
        }

        Building AddArenaBuilding(BuildingType type, PointF point, int health, int side)
        {
            Building building = AddRivalBuilding(type, point, health);
            building.FactionSide = side;
            return building;
        }

        PointF ArenaPost(int slot, int index)
        {
            PointF start = Field.FactionStarts[slot];
            return Plus(start, (slot % 2 == 0 ? 1 : -1) * (89 + (index % 3) * 26), (index % 7 - 3) * 29);
        }

        void PostArenaUnit(int slot, Role role, PointF point)
        {
            Unit unit = AddUnit(role, point, slot + 1);
            Assign(unit, Job.Hold, null, WalkableGoal(ArenaPost(slot, unit.Id)));
        }

        Role ArenaRole(int slot, int index)
        {
            if (Elapsed > 100 && index % 7 == 6) return Role.Siege;
            if (index % 5 == (slot == 3 ? 2 : 4)) return Role.Brute;
            return index % 3 == (slot == 2 ? 0 : 1) ? Role.Skirmisher : Role.Raider;
        }

        void BeginArena()
        {
            Phase = Phase.Raid;
            Countdown = 0;
            for (int i = 0; i < Arena.Rivals.Length; i++)
                if (Arena.Rivals[i] != null) Arena.Rivals[i].NextRaid = Elapsed + 5 + i * 4;
            Alert("对抗开始 · 攻破所有敌方指挥所");
            EventSound = "raid";
        }

        void UpdateArena(float dt)
        {
            for (int slot = 0; slot < Arena.Rivals.Length; slot++)
            {
                RivalBase rival = Arena.Rivals[slot];
                if (rival == null || !rival.Headquarters.Alive) continue;
                int side = slot + 1;
                int level = (int)Arena.Settings.Opponents[slot];
                rival.Supply = Math.Min(170, rival.Supply + dt * (rival.Warehouse.Alive ? 1.15f + level : .48f + level * .2f));
                if (rival.Barracks.Alive && Elapsed >= rival.NextTraining) TrainArena(slot, rival, level);

                if (Elapsed >= rival.NextDefenseCheck)
                {
                    rival.NextDefenseCheck = Elapsed + 2.5f;
                    Building threat = ArenaThreat(rival.Headquarters) ? rival.Headquarters :
                        ArenaThreat(rival.Barracks) ? rival.Barracks : ArenaThreat(rival.Warehouse) ? rival.Warehouse : null;
                    rival.Defending = threat != null;
                    if (threat != null)
                        foreach (Unit unit in Units)
                        {
                            if (unit.Side != side || !unit.Active || unit.Job != Job.Hold) continue;
                            PointF post = WalkableGoal(Plus(threat.Pos, (slot % 2 == 0 ? 1 : -1) * (70 + unit.Id % 3 * 21),
                                (unit.Id % 7 - 3) * 23));
                            if (DistanceSquared(unit.TargetPoint, post) > 38 * 38) Assign(unit, Job.Hold, null, post);
                        }
                }

                if (Phase == Phase.Ready || rival.Defending || Elapsed < rival.NextRaid) continue;
                rival.NextRaid = Elapsed + 6;
                List<Unit> reserves = Units.FindAll(u => u.Side == side && u.Active && u.Job == Job.Hold);
                int strength = Math.Min(3 + level * 2, reserves.Count - 2);
                if (strength < 2) continue;
                Building target = ChooseArenaRaid(rival);
                if (target == null) continue;
                reserves.Sort((a, b) => DistanceSquared(a.Pos, target.Pos).CompareTo(DistanceSquared(b.Pos, target.Pos)));
                for (int i = 0; i < strength; i++) Assign(reserves[i], Job.Attack, target, target.Pos);
                rival.Raids++;
                rival.NextRaid = Elapsed + 47 - level * 7;
                string notice = ArenaSettings.Names[slot] + "出击 · 目标 " + ArenaFactionName(target.Side);
                Record(notice);
                if (AreHostile(0, side) && !AreHostile(0, target.Side)) { Alert(notice); EventSound = "raid"; }
            }
        }

        void TrainArena(int slot, RivalBase rival, int level)
        {
            rival.NextTraining = Elapsed + 2;
            int side = slot + 1, population = 0;
            foreach (Unit unit in Units)
                if (unit.Side == side && unit.Active) population++;
            if (population >= 10 + level * 4) return;
            Role role = ArenaRole(slot, rival.Recruited);
            int cost = role == Role.Siege ? 44 : role == Role.Brute ? 32 : role == Role.Skirmisher ? 24 : 19;
            if (rival.Supply < cost) return;
            PointF exit = FindSpawn(rival.Barracks);
            if (exit.IsEmpty) return;
            rival.Supply -= cost;
            rival.Recruited++;
            rival.NextTraining = Elapsed + (role == Role.Siege ? 11 : 9) - level * 1.65f;
            PostArenaUnit(slot, role, exit);
        }

        bool ArenaThreat(Building site)
        {
            return site.Alive && Units.Exists(u => u.Active && AreHostile(u.Side, site.Side) && u.Damage > 0 &&
                DistanceSquared(u.Pos, site.Pos) < 222 * 222);
        }

        Building ChooseArenaRaid(RivalBase rival)
        {
            Building target = rival.Raids % 2 == 1 && Hall.Alive && AreHostile(rival.Headquarters.Side, Hall.Side)
                ? Hall : ArenaTarget(rival.Headquarters.Side, rival.Headquarters.Pos);
            if (target == null) return null;
            Building headquarters = target;
            if (rival.Raids % 3 == 2) return headquarters;
            float best = DistanceSquared(rival.Headquarters.Pos, headquarters.Pos) + 16000;
            foreach (Building site in Buildings)
            {
                if (!site.Alive || site.Side != headquarters.Side ||
                    (site.Type != BuildingType.Warehouse && site.Type != BuildingType.Barracks && !IsProducer(site.Type))) continue;
                float distance = DistanceSquared(rival.Headquarters.Pos, site.Pos);
                if (distance >= best) continue;
                best = distance;
                target = site;
            }
            return target;
        }

        Building ArenaTarget(int side, PointF from)
        {
            Building target = Hall.Alive && AreHostile(side, Hall.Side) ? Hall : null;
            float best = target == null ? float.MaxValue : DistanceSquared(from, target.Pos);
            foreach (RivalBase rival in Arena.Rivals)
            {
                if (rival == null || !rival.Headquarters.Alive || !AreHostile(side, rival.Headquarters.Side)) continue;
                float distance = DistanceSquared(from, rival.Headquarters.Pos);
                if (distance >= best) continue;
                best = distance;
                target = rival.Headquarters;
            }
            return target;
        }

        public string ArenaFactionName(int side)
        {
            return ArenaSettings.Names[ArenaFaction(side)];
        }

        void SettleArena()
        {
            int defeated = 0;
            bool allyAlive = false;
            foreach (RivalBase rival in Arena.Rivals)
            {
                if (rival == null) continue;
                int side = rival.Headquarters.Side;
                bool hostile = AreHostile(0, side);
                if (rival.Headquarters.Alive)
                {
                    if (!hostile) allyAlive = true;
                    continue;
                }
                if (hostile) defeated++;
                if (rival.Eliminated) continue;
                rival.Eliminated = true;
                EliminateArenaFaction(side);
            }
            if (!Hall.Alive && !Arena.PlayerEliminated)
            {
                Arena.PlayerEliminated = true;
                EliminateArenaFaction(0);
                Construction.Clear();
                Researching = null;
                ResearchProgress = 0;
            }

            Wave = defeated;
            if (!Hall.Alive && !allyAlive)
            {
                Phase = Phase.Lost;
                EventSound = "raid";
                return;
            }
            if (defeated < Arena.Settings.HostileAiCount) return;
            Phase = Phase.Won;
            Wave = StageWaves;
            Alert("所有敌方指挥所均已攻破");
            EventSound = "complete";
        }

        void EliminateArenaFaction(int side)
        {
            foreach (Building building in Buildings)
            {
                if (building.Side != side) continue;
                building.Hp = 0;
                building.Training.Clear();
            }
            foreach (Unit unit in Units)
                if (unit.Side == side) unit.Dead = true;
            Units.RemoveAll(u => u.Dead);
            RebuildNav();
            string notice = ArenaFactionName(side) + "指挥所失守 · 已出局";
            Alert(notice);
            Record(notice);
        }
    }
}
