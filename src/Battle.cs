using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Serialization;

namespace Qingxi
{
    enum Role { Worker, Guard, Archer, Medic, Raider, Skirmisher, Brute, Siege, Pikeman, Crossbowman, Engineer }
    enum BuildingType { Hall, Clinic, Tower, Barracks, Wall, Farm, Grove, Quarry, Pulse, Warehouse, House }
    enum Resource { Wood, Stone, Food }
    enum Job { Idle, Move, Gather, Farm, Rescue, Carry, Treat, Escort, Attack, AttackMove, Return, Pickup, Replant, SquadSupport, Hold, Repair }
    enum Phase { Ready, Raid, Won, Lost }
    enum EffectKind { Arrow, Slash, MoveOrder, Text, AttackOrder, Sparks, Dust, Heal, Pulse, Repair }

    [DataContract]
    class Unit
    {
        [DataMember] public PointF Pos, PreviousPos, Anchor, TargetPoint, ReturnPoint;
        [DataMember] public int Id, Hp, MaxHp, Cargo;
        [DataMember] public float Radius, Speed, Reach, Cooldown, Work, Bleed, Hit, Facing = 1;
        [DataMember] public float Stride, Swing, SeekAt;
        [DataMember] public int Damage;
        [DataMember] public int Level = 1, Experience, BaseHp, BaseDamage, BaseReach, EquipmentEra;
        [DataMember] public Equipment Weapon, Armor;
        [DataMember] public bool Down, Dead, Moving, FromFarm;
        [DataMember] public bool AutoTask;
        [DataMember] public WorkerMode Automation;
        [DataMember] public float NextAutoCheck, ReviewWorkAt;
        [DataMember] public Role Role;
        [DataMember] public Resource CargoType;
        [DataMember] public Job Job;
        [DataMember] public object Target;
        [DataMember] public Unit Carrier, Passenger, Engaged;
        [DataMember(EmitDefaultValue = false)] public Unit[] SupportSquad;
        [DataMember(EmitDefaultValue = false)] public bool SupportMoveOrder;
        [DataMember(EmitDefaultValue = false)] public bool SupportHoldOrder;
        [DataMember(EmitDefaultValue = false)] public Job RescueResumeJob;
        [DataMember(EmitDefaultValue = false)] public Unit RescueResumeAlly;
        [DataMember(EmitDefaultValue = false)] public Unit[] MarchSquad;
        [DataMember(EmitDefaultValue = false)] public Unit[] ReturnSquad;
        [DataMember(EmitDefaultValue = false)] public int RaidOrigin;
        [DataMember(EmitDefaultValue = false)] public int RaidStep;
        [DataMember(EmitDefaultValue = false)] public int FactionSide;
        [DataMember] public Building InClinic;

        public PointF PathGoal;
        public int PathCell = -1, PathVersion = -1;
        public float RepathAt, PathReach;
        public Queue<PointF> Route = new Queue<PointF>();
        public Equipment LootTarget;
        public float NextLootCheck;

        [OnDeserializing]
        void ResetNavigation(StreamingContext unused)
        {
            PathCell = -1;
            PathVersion = -1;
            Route = new Queue<PointF>();
        }

        public bool Enemy { get { return Battle.IsEnemyRole(Role); } }
        public int Side { get { return Enemy ? Math.Max(1, FactionSide) : 0; } }
        public bool Active { get { return !Dead && !Down && InClinic == null; } }
        public bool Ranged { get { return Role == Role.Archer || Role == Role.Crossbowman || Role == Role.Skirmisher || Role == Role.Siege; } }
    }

    [DataContract]
    class Building
    {
        [DataMember] public BuildingType Type;
        [DataMember] public PointF Pos;
        [DataMember] public int Hp, MaxHp;
        [DataMember] public float Radius, Progress, Cooldown, Hit;
        [DataMember] public CropStage Crop;
        [DataMember] public float CropProgress;
        [DataMember] public int HarvestRemaining;
        [DataMember] public Deposit Ore;
        [DataMember] public PointF? Rally;
        [DataMember] public List<TrainingOrder> Training { get; private set; }
        [DataMember] public float NextExitCheck;
        [DataMember] public bool ExitBlocked;
        [DataMember(EmitDefaultValue = false)] public bool Enemy;
        [DataMember(EmitDefaultValue = false)] public int FactionSide;
        public int Side { get { return Enemy ? Math.Max(1, FactionSide) : 0; } }
        public bool Ready { get { return Progress >= 1; } }
        public bool Alive { get { return Hp > 0; } }
        public bool SupportsRally { get { return !Enemy && (Type == BuildingType.Barracks || Type == BuildingType.Clinic); } }

        public Building() { Training = new List<TrainingOrder>(); }
    }

    [DataContract]
    class Deposit
    {
        [DataMember] public Resource Type;
        [DataMember] public PointF Pos;
        [DataMember] public int Stock, Capacity;
        [DataMember] public float Regrowth;
        [DataMember] public float Radius;
        [DataMember] public Renewal Regeneration;
        [DataMember] public float RenewalProgress;
        public bool CanRenew { get { return Type != Resource.Stone && Capacity > 0; } }
        public bool NeedsReplant { get { return CanRenew && (Regeneration != Renewal.None || Stock <= 4); } }
    }

    [DataContract]
    struct Effect
    {
        [DataMember] public PointF From, To;
        [DataMember] public float Life, Duration;
        [DataMember] public EffectKind Kind;
        [DataMember] public bool Enemy;
        [DataMember] public string Caption;
    }

    partial class Battle
    {
        public const int Cols = 52, Rows = 30, Cell = 32;
        const int MapRevision = 1;
        public const int Width = Cell * Cols, Height = Cell * Rows;
        public const int ArenaWidth = 2304, ArenaHeight = 1536;
        public const int FinalWave = 8, UnitCap = 40;
        public const int WaveBreakSeconds = 32;
        public static readonly PointF[] Entrances = { new PointF(Width - 20, 254), new PointF(550, 19), new PointF(Width - 23, Height - 132) };
        public static readonly string[] EntranceNames = { "东侧驿道", "北侧山口", "东南河谷" };
        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Deposit> Deposits = new List<Deposit>();
        public readonly List<Effect> Effects = new List<Effect>(128);
        public readonly List<string> Log = new List<string>();
        public readonly int[] Bank = { 155, 85, 94 };
        public readonly Building Hall;
        public Phase Phase = Phase.Ready;
        public float Countdown = 60, Elapsed;
        public int Wave, Gathered, Built, Recovered, Defeated, LostUnits;
        public string Notice = "", EventSound = "";
        public float NoticeTime;

        const int NavCapacity = (ArenaWidth / Cell) * (ArenaHeight / Cell), RoutesPerTick = 7;
        int NavColumns { get { return Field.Width / Cell; } }
        int NavRows { get { return Field.Height / Cell; } }
        struct ObstacleCircle { public PointF Center; public float RadiusSquared; }
        readonly List<ObstacleCircle>[] nearby = new List<ObstacleCircle>[NavCapacity];
        readonly bool[] blocked = new bool[NavCapacity];
        readonly float[] costs = new float[NavCapacity], priorities = new float[NavCapacity];
        readonly int[] cameFrom = new int[NavCapacity], seen = new int[NavCapacity], openSlot = new int[NavCapacity];
        readonly int[] heap = new int[NavCapacity + 1], path = new int[NavCapacity];
        readonly Queue<Role> reinforcements = new Queue<Role>();
        readonly Random random = new Random(81);
        float spawnClock;
        int spawned, serial, revision, searching, heapCount, routeBudget, randomDraws;

        public Battle() : this(0) { }

        public Battle(int stage, Battle previous = null, ArenaSettings settings = null)
        {
            StageIndex = stage;
            if (settings != null && Battlefield.IsSkirmishStage(stage))
            {
                Arena = new ArenaMatch { Settings = settings.Copy() };
                PointF start = Field.FactionStarts[Arena.Settings.Player];
                Hall = AddBuilding(BuildingType.Hall, start, true);
                AddBuilding(BuildingType.Clinic, Plus(start, 0, 112), true);
                SetUpArena();
                return;
            }
            Hall = AddBuilding(BuildingType.Hall, Field.Hall, true);
            AddBuilding(BuildingType.Clinic, Field.Clinic, true);
            if (IsSkirmish) { SetUpSkirmish(); return; }
            if (stage > 0) { SetUpOutpost(previous); return; }
            AddClassicDeposits();
            RebuildNav();
            AddUnit(Role.Worker, new PointF(357, 252));
            AddUnit(Role.Worker, new PointF(384, 277));
            AddUnit(Role.Worker, new PointF(363, 307));
            AddUnit(Role.Guard, new PointF(560, 280));
            AddUnit(Role.Guard, new PointF(583, 312));
            AddUnit(Role.Guard, new PointF(552, 343));
            AddUnit(Role.Archer, new PointF(509, 254));
            AddUnit(Role.Archer, new PointF(541, 370));
            Unit scout = AddUnit(Role.Guard, new PointF(699, 288));
            scout.Hp = 0;
            scout.Down = true;
            scout.Bleed = 90;
            scout.ReturnPoint = new PointF(598, 288);
            Record("东路发现一名负伤的斥候。");
            Record("首波敌军将在 60 秒后抵达。");
        }

        void AddClassicDeposits()
        {
            AddDeposit(Resource.Wood, 315, 139, 420, 32);
            AddDeposit(Resource.Wood, 313, 510, 360, 29);
            AddDeposit(Resource.Wood, 928, 114, 350, 29);
            AddDeposit(Resource.Wood, 1244, 154, 350, 30);
            AddDeposit(Resource.Stone, 734, 143, 330, 25);
            AddDeposit(Resource.Stone, 877, 426, 280, 24);
            AddDeposit(Resource.Stone, 1220, 503, 300, 25);
            AddDeposit(Resource.Food, 360, 382, 340, 28);
            AddDeposit(Resource.Food, 592, 484, 360, 28);
            AddDeposit(Resource.Food, 1020, 654, 360, 28);
            AddOuterDeposits();
        }

        public int NextEntrance { get { return RaidEntrance(Wave + 1, 0); } }
        public int ActiveEntrance { get { return RaidEntrance(Wave, 0); } }
        public int SecondEntrance { get { return RaidEntrance(Wave, 2); } }
        public int Cleared { get { return !IsSkirmish && (Phase == Phase.Raid || Phase == Phase.Lost) ? Math.Max(0, Wave - 1) : Wave; } }
        public int Enemies { get { return CountLiving(true) + reinforcements.Count; } }
        public int Population { get { return CountLiving(false); } }

        int CountLiving(bool enemy)
        {
            int count = 0;
            foreach (Unit u in Units) if (!u.Dead && u.Enemy == enemy) count++;
            return count;
        }

        public static bool IsEnemyRole(Role role) { return role >= Role.Raider && role <= Role.Siege; }

        public PointF? HostilePosition(object target)
        {
            var unit = target as Unit;
            if (unit != null && unit.Active && AreHostile(0, unit.Side)) return unit.Pos;
            var building = target as Building;
            return building != null && building.Alive && AreHostile(0, building.Side) ? (PointF?)building.Pos : null;
        }

        public static string RoleName(Role role)
        {
            switch (role)
            {
                case Role.Worker: return "村民";
                case Role.Guard: return "刀盾兵";
                case Role.Archer: return "弓手";
                case Role.Medic: return "医护兵";
                case Role.Engineer: return "修理工";
                case Role.Pikeman: return "长矛兵";
                case Role.Crossbowman: return "弩手";
                case Role.Raider: return "袭击者";
                case Role.Skirmisher: return "游弓手";
                case Role.Siege: return "破城机";
                default: return "重甲敌兵";
            }
        }

        public static string BuildingName(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Hall: return "村庄议事堂";
                case BuildingType.Clinic: return "医庐";
                case BuildingType.Tower: return "箭塔";
                case BuildingType.Barracks: return "兵营";
                case BuildingType.Farm: return "农田";
                case BuildingType.Grove: return "林场";
                case BuildingType.Quarry: return "采石场";
                case BuildingType.Pulse: return "脉冲塔";
                case BuildingType.Warehouse: return "仓库";
                case BuildingType.House: return "民居";
                default: return "木栅栏";
            }
        }

        public static string BuildingName(Building building)
        {
            if (!building.Enemy) return BuildingName(building.Type);
            return building.Type == BuildingType.Hall ? "敌军指挥所" : "敌军" + BuildingName(building.Type);
        }

        public static string ResourceName(Resource type)
        {
            return type == Resource.Wood ? "木材" : type == Resource.Stone ? "石料" : "粮食";
        }

        public static int[] Cost(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Clinic: return new[] { 60, 25, 0 };
                case BuildingType.Tower: return new[] { 60, 28, 0 };
                case BuildingType.Barracks: return new[] { 80, 30, 0 };
                case BuildingType.Farm: return new[] { 35, 0, 0 };
                case BuildingType.Grove: return new[] { 30, 8, 0 };
                case BuildingType.Quarry: return new[] { 45, 5, 0 };
                case BuildingType.Pulse: return new[] { 90, 58, 16 };
                case BuildingType.Warehouse: return new[] { 48, 18, 0 };
                case BuildingType.House: return new[] { 32, 8, 0 };
                default: return new[] { 18, 6, 0 };
            }
        }

        public static int[] Cost(Role role)
        {
            if (role == Role.Guard) return new[] { 18, 0, 38 };
            if (role == Role.Archer) return new[] { 30, 0, 32 };
            if (role == Role.Pikeman) return new[] { 22, 8, 34 };
            if (role == Role.Crossbowman) return new[] { 35, 16, 38 };
            if (role == Role.Medic) return new[] { 12, 0, 38 };
            if (role == Role.Engineer) return new[] { 25, 8, 28 };
            return new[] { 0, 0, 28 };
        }

        public static float Radius(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Hall: return 37;
                case BuildingType.Clinic: return 29;
                case BuildingType.Tower: return 19;
                case BuildingType.Barracks: return 34;
                case BuildingType.Farm: case BuildingType.Grove: case BuildingType.Quarry: return 26;
                case BuildingType.Pulse: return 20;
                case BuildingType.Warehouse: return 25;
                case BuildingType.House: return 22;
                default: return 15;
            }
        }

        public static float RiverX(float y) { return 181 + 31 * (float)Math.Sin(y / 125) + 13 * (float)Math.Sin(y / 46); }
        public static bool Bridge(float y) { return Math.Abs(y - 176) < 22 || Math.Abs(y - 484) < 22 || Math.Abs(y - 720) < 22; }
        public static PointF Snap(PointF p) { return new PointF((int)(p.X / Cell) * Cell + 16, (int)(p.Y / Cell) * Cell + 16); }
        public static PointF Plus(PointF a, float x, float y) { return new PointF(a.X + x, a.Y + y); }
        public static float DistanceSquared(PointF a, PointF b) { float x = a.X - b.X, y = a.Y - b.Y; return x * x + y * y; }
        public static float Distance(PointF a, PointF b) { return (float)Math.Sqrt(DistanceSquared(a, b)); }
        static float Limit(float value, float max) { return Math.Max(12, Math.Min(max - 12, value)); }
        int Index(PointF p) { return Math.Min(NavColumns - 1, Math.Max(0, (int)(p.X / Cell))) + NavColumns * Math.Min(NavRows - 1, Math.Max(0, (int)(p.Y / Cell))); }
        PointF Center(int i) { return new PointF((i % NavColumns) * Cell + 16, (i / NavColumns) * Cell + 16); }

        Building AddBuilding(BuildingType type, PointF p, bool ready)
        {
            int hp = type == BuildingType.Hall ? 980 : type == BuildingType.Wall ? 245 : type == BuildingType.Tower ? 270 : IsProducer(type) ? 155 : 300;
            var result = new Building { Type = type, Pos = p, Radius = Radius(type), MaxHp = hp, Hp = ready ? hp : hp / 3, Progress = ready ? 1 : 0 };
            Buildings.Add(result);
            return result;
        }

        void AddDeposit(Resource type, int x, int y, int stock, int radius)
        {
            Deposits.Add(new Deposit { Type = type, Pos = new PointF(x, y), Stock = stock, Capacity = stock, Radius = radius });
        }

        void AddOuterDeposits()
        {
            AddDeposit(Resource.Wood, 1500, 383, 300, 30);
            AddDeposit(Resource.Stone, 1523, 632, 260, 25);
            AddDeposit(Resource.Food, 1275, 864, 290, 28);
        }

        Unit AddUnit(Role role, PointF p, int factionSide = 0)
        {
            int hp, damage, speed, reach;
            switch (role)
            {
                case Role.Worker: hp = 52; damage = 0; speed = 74; reach = 0; break;
                case Role.Guard: hp = 108; damage = 22; speed = 81; reach = 23; break;
                case Role.Archer: hp = 66; damage = 16; speed = 79; reach = 143; break;
                case Role.Pikeman: hp = 96; damage = 18; speed = 77; reach = 40; break;
                case Role.Crossbowman: hp = 74; damage = 24; speed = 73; reach = 168; break;
                case Role.Medic: hp = 62; damage = 0; speed = 88; reach = 0; break;
                case Role.Engineer: hp = 70; damage = 0; speed = 84; reach = 0; break;
                case Role.Raider: hp = 70; damage = 13; speed = 60; reach = 23; break;
                case Role.Skirmisher: hp = 54; damage = 12; speed = 55; reach = 127; break;
                case Role.Siege: hp = 118; damage = 18; speed = 38; reach = 126; break;
                default: hp = 135; damage = 21; speed = 44; reach = 28; break;
            }
            if (IsEnemyRole(role))
            {
                int raidStrength = factionSide > 0
                    ? (int)Arena.Settings.Opponents[factionSide - 1] - 1 + Math.Min(2, Arena.Rivals[factionSide - 1].Raids / 3)
                    : IsSkirmish ? 1 + Math.Min(3, Rival.Raids / 2) : Wave - 1 + StageIndex * 2;
                if (raidStrength > 0)
                {
                    hp += hp * raidStrength / 12;
                    damage += raidStrength * 2;
                    speed += raidStrength;
                }
            }
            var unit = new Unit { Id = ++serial, Role = role, FactionSide = factionSide, Pos = p, PreviousPos = p, Anchor = p, Hp = hp, MaxHp = hp, BaseHp = hp, Damage = damage, BaseDamage = damage, Speed = speed, Reach = reach, BaseReach = reach, Radius = role == Role.Brute || role == Role.Siege ? 12 : 8, Cooldown = (float)SampleRandom() * .5f };
            ApplyUpgrades(unit, true);
            Units.Add(unit);
            return unit;
        }

        double SampleRandom() { randomDraws++; return random.NextDouble(); }
        int NextRandom(int maximum) { return (int)(SampleRandom() * maximum); }

        public void Record(string text)
        {
            Log.Insert(0, text);
            if (Log.Count > 6) Log.RemoveAt(Log.Count - 1);
        }

        public void Alert(string message) { Notice = message; NoticeTime = 3.2f; }

        public bool CanPay(int[] cost) { return !PlayerEliminated && Bank[0] >= cost[0] && Bank[1] >= cost[1] && Bank[2] >= cost[2]; }
        void Pay(int[] cost) { for (int i = 0; i < Bank.Length; i++) Bank[i] -= cost[i]; }

        public string PlacementError(BuildingType type, PointF p)
        {
            float r = Radius(type);
            if (p.X < (Field.Classic ? 251 : 51) || p.X > Field.Width - 60 || p.Y < 51 || p.Y > Field.Height - 45) return "请在战场空地上建造";
            if (Field.Blocks(p) || (!Field.Classic && (Field.Blocks(Plus(p, r, 0)) || Field.Blocks(Plus(p, -r, 0)) ||
                Field.Blocks(Plus(p, 0, r)) || Field.Blocks(Plus(p, 0, -r)))) ||
                Deposits.Exists(d => Distance(d.Pos, p) < r + d.Radius + 9)) return "这里有地形或资源点";
            bool forward = Arena != null ? DistanceSquared(Hall.Pos, p) > 365 * 365 : IsSkirmish && p.X > Field.Skirmish.RivalLine - 20;
            if (forward && !Units.Exists(u => u.Role == Role.Worker && u.Active && DistanceSquared(u.Pos, p) <= 120 * 120))
                return "前线施工需要附近有村民";
            if (Buildings.Exists(b => b.Alive && Distance(b.Pos, p) < b.Radius + r + (type == BuildingType.Wall && b.Type == BuildingType.Wall ? 0 : 8))) return "此处与现有建筑重叠";
            if (Units.Exists(u => !u.Dead && u.Carrier == null && u.InClinic == null && Distance(u.Pos, p) < r + u.Radius + 3)) return "请先移开施工位置上的单位";
            if (type == BuildingType.Quarry && QuarrySource(p) == null) return "采石场必须靠近仍有储量的石矿";
            return null;
        }

        public Unit Recruit(Role role, Building preferred)
        {
            if (PlayerEliminated) return null;
            if (role != Role.Worker) return null;
            BuildingType type = RecruitAt(role);
            Building building = preferred != null && !preferred.Enemy && preferred.Type == type && preferred.Alive && preferred.Ready
                ? preferred : Buildings.Find(b => !b.Enemy && b.Type == type && b.Alive && b.Ready);
            if (building == null) { Alert("需要一座已完工的" + BuildingName(type)); return null; }
            if (Population + ReservedPopulation >= PopulationLimit) { Alert("村庄人口已满，可建造民居"); return null; }
            int[] cost = Cost(role);
            if (!CanPay(cost)) { Alert("招募资源不足"); return null; }
            PointF exit = FindSpawn(building);
            if (exit.IsEmpty) { Alert("请让开建筑周围的空地"); return null; }
            Pay(cost);
            return FinishRecruitment(role, building, exit);
        }

        Unit FinishRecruitment(Role role, Building building, PointF exit)
        {
            Unit unit = AddUnit(role, exit);
            if (building.Rally.HasValue) Assign(unit, Job.Move, null, WalkableGoal(building.Rally.Value));
            Record(RoleName(role) + (UsesTrainingQueue(role) ? "训练完成。" : "已加入村庄。"));
            EventSound = "complete";
            return unit;
        }

        PointF FindSpawn(Building building)
        {
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < 16; i++)
                {
                    double angle = i * Math.PI / 8 + .3;
                    float distance = building.Radius + 21 + ring * 15;
                    PointF p = Plus(building.Pos, (float)Math.Cos(angle) * distance, (float)Math.Sin(angle) * distance);
                    if (p.X > 14 && p.X < Field.Width - 14 && p.Y > 14 && p.Y < Field.Height - 14 && !Obstacle(p) && !Units.Exists(u => !u.Dead && Distance(u.Pos, p) < 16)) return p;
                }
            return PointF.Empty;
        }

        public void Issue(List<Unit> selected, object target, PointF p, bool replant = false, List<Unit> squad = null)
        {
            var active = selected.FindAll(u => !u.Enemy && u.Active && u.Passenger == null);
            if (active.Count == 0)
            {
                bool carrying = target == null && March(active, Job.Move, null, p, squad ?? selected);
                Alert(carrying ? "医护兵正在送医 · 康复后返回编队" : "先选择可以行动的己方单位");
                return;
            }
            var person = target as Unit;
            var site = target as Building;
            var resource = target as Deposit;
            var equipment = target as Equipment;
            if (equipment != null)
            {
                if (GroundEquipment.Contains(equipment)) OrderPickup(active, equipment);
                return;
            }
            if (HostilePosition(target).HasValue)
            {
                AttackOrder(selected, target, p, squad);
                return;
            }
            if (site != null && OrderRepair(active, site)) return;
            if (person != null && !person.Enemy && person.Down && !person.Dead)
            {
                if (person.Carrier != null || person.InClinic != null) { Alert("这名伤员已经在救治中"); return; }
                if (ClinicNear(person.Pos) == null) { Alert("请先建造一座可用的医庐"); return; }
                Units.ForEach(u => { if (u.Job == Job.Rescue && u.Target == person) Idle(u); });
                Unit rescuer = ChooseRescuer(active, person.Pos);
                Assign(rescuer, Job.Rescue, person, p);
                Alert(RoleName(rescuer.Role) + "正在前往救援");
            }
            else if (resource != null)
            {
                var workers = active.FindAll(u => u.Role == Role.Worker);
                if (workers.Count == 0) { Alert("只有村民可以采集资源"); return; }
                if ((replant || resource.Stock == 0) && !resource.CanRenew) { Alert("石矿不可再生，请改用其他矿点"); return; }
                bool sow = resource.NeedsReplant || replant && resource.Stock < resource.Capacity;
                foreach (Unit u in workers) Assign(u, sow ? Job.Replant : Job.Gather, resource, resource.Pos);
                Alert(sow ? "村民前往补种，成熟后继续采集" : "村民开始采集" + ResourceName(resource.Type));
            }
            else if (site != null && !site.Enemy && site.Alive && IsProducer(site.Type))
            {
                var workers = active.FindAll(u => u.Role == Role.Worker);
                if (workers.Count == 0) { Alert("先选择村民，再右键生产建筑"); return; }
                foreach (Unit u in workers) Assign(u, Job.Farm, site, site.Pos);
                Alert("村民将在" + BuildingName(site.Type) + "生产并运回资源");
            }
            else if (site != null && !site.Enemy && site.Alive && site.Type == BuildingType.Clinic)
            {
                int injured = 0;
                foreach (Unit u in active)
                {
                    if (u.Hp >= u.MaxHp) continue;
                    u.ReturnPoint = u.Role == Role.Worker ? u.Pos : u.Anchor;
                    Assign(u, Job.Treat, site, site.Pos);
                    injured++;
                }
                Alert(injured > 0 ? "受伤的单位将前往医庐，康复后自动归队" : "所选单位状态良好");
            }
            else if (person != null && !person.Enemy && person.Active && active.Exists(u => u.Role == Role.Medic && u != person))
            {
                foreach (Unit u in active)
                    if (u.Role == Role.Medic && u != person) Assign(u, Job.Escort, person, person.Pos);
                March(active.FindAll(u => u.Role != Role.Medic && u != person), Job.Move, null, p);
                Alert("医护兵正在跟随并支援" + RoleName(person.Role));
            }
            else if (March(active, Job.Move, null, p, squad ?? selected)) Alert("医护兵随队移动 · 治疗和救援队友");
            AddEffect(p, p, .62f, EffectKind.MoveOrder);
            EventSound = "command";
        }

        public void AttackOrder(List<Unit> selected, object target, PointF destination, List<Unit> squad = null)
        {
            var troops = selected.FindAll(u => !u.Enemy && u.Active && u.Passenger == null && CanMarchWithFighters(u));
            int fighters = 0;
            foreach (Unit u in troops) if (u.Damage > 0) fighters++;
            if (fighters == 0) { Alert("先选择可以战斗的己方部队"); return; }
            PointF? hostile = HostilePosition(target);
            if (hostile.HasValue) destination = hostile.Value;
            else target = null;
            bool supporting = March(troops, target == null ? Job.AttackMove : Job.Attack, target, destination, squad ?? selected);
            AddEffect(destination, destination, .77f, EffectKind.AttackOrder);
            EventSound = "command";
            var site = target as Building;
            string order = target == null ? " 名战士向目标进攻移动" :
                site != null ? " 名战士进攻" + BuildingName(site) : " 名战士攻击目标并接战附近敌军";
            Alert(fighters + order + (supporting ? " · 医护兵后排支援" : ""));
        }

        public void HoldOrder(List<Unit> selected, PointF destination, List<Unit> squad)
        {
            var troops = selected.FindAll(u => !u.Enemy && u.Active && u.Passenger == null && CanMarchWithFighters(u));
            if (!troops.Exists(u => u.Damage > 0)) return;
            March(troops, Job.Hold, null, destination, squad ?? selected);
            AddEffect(destination, destination, .75f, EffectKind.MoveOrder);
            EventSound = "command";
            Alert("部队前往守位 · 截击后返回守位点");
        }

        static bool CanMarchWithFighters(Unit unit)
        {
            return unit.Damage > 0 || unit.Role == Role.Medic || unit.Role == Role.Engineer;
        }

        bool March(List<Unit> troops, Job job, object target, PointF destination, List<Unit> squad = null)
        {
            var carriers = squad == null ? null : squad.FindAll(u => u.Role == Role.Medic && !u.Enemy && u.Active &&
                u.Passenger != null && (squad.Contains(u.Passenger) || (squad.Count > 1 && u.SupportSquad != null)));
            bool carrying = carriers != null && carriers.Count > 0;
            if (troops.Count == 0 && !carrying) return false;
            var medics = troops.FindAll(u => u.Role == Role.Medic);
            var engineers = troops.FindAll(u => u.Role == Role.Engineer);
            bool repairSupport = engineers.Count > 0 && engineers.Count < troops.Count;
            var marching = repairSupport ? troops.FindAll(u => u.Role != Role.Engineer) : troops;
            var formation = medics.Count > 0 ? marching.FindAll(u => u.Role != Role.Medic) : marching;
            var casualties = squad != null && (medics.Count > 0 || carrying) ? squad.FindAll(u => !u.Enemy && u.Down && !u.Dead) : null;
            bool supporting = carrying || (medics.Count > 0 && (formation.Count > 0 || (casualties != null && casualties.Count > 0)));
            if (!supporting) formation = marching;
            PointF center = PointF.Empty;
            var moving = formation.Count > 0 ? formation : troops.Count > 0 ? troops : carriers;
            foreach (Unit u in moving) center = Plus(center, u.Pos.X / moving.Count, u.Pos.Y / moving.Count);
            if (formation.Count > 0) MarchFormation(formation, job, target, destination, center);
            var orderedSquad = squad != null && squad.Count > 1
                ? squad.FindAll(u => !u.Enemy && !u.Dead && (job == Job.Move || CanMarchWithFighters(u))).ToArray() : null;
            if (orderedSquad != null && orderedSquad.Length < 2) orderedSquad = null;
            foreach (Unit unit in troops) unit.MarchSquad = orderedSquad;
            bool movingOrder = job == Job.Move;
            bool holdingOrder = job == Job.Hold;
            PointF rally = movingOrder || holdingOrder ? WalkableGoal(destination) : destination;
            if (orderedSquad != null)
                foreach (Unit casualty in orderedSquad)
                    if (casualty.Down) SetSquadReturn(casualty, orderedSquad, rally);

            if (supporting || repairSupport)
            {
                var teammates = new List<Unit>(troops);
                if (casualties != null) teammates.AddRange(casualties);
                if (carrying) teammates.AddRange(carriers);
                Unit[] roster = teammates.ToArray();
                if (repairSupport)
                    foreach (Unit engineer in engineers)
                        AssignSquadSupport(engineer, roster, center, rally, movingOrder, holdingOrder,
                            engineer.Job == Job.Repair || engineer.Job == Job.Return);
                if (supporting)
                    foreach (Unit medic in medics)
                        AssignSquadSupport(medic, roster, center, rally, movingOrder, holdingOrder);
                if (carrying)
                    foreach (Unit medic in carriers)
                    {
                        medic.Anchor = center;
                        medic.TargetPoint = rally;
                        medic.SupportSquad = roster;
                        medic.SupportMoveOrder = movingOrder;
                        medic.SupportHoldOrder = holdingOrder;
                    }
            }
            return supporting;
        }

        static void AssignSquadSupport(Unit unit, Unit[] roster, PointF center, PointF rally, bool moving, bool holding, bool returning = false)
        {
            Assign(unit, returning ? Job.Return : Job.SquadSupport, null, rally);
            unit.Anchor = center;
            unit.SupportSquad = roster;
            unit.SupportMoveOrder = moving;
            unit.SupportHoldOrder = holding;
        }

        void MarchFormation(List<Unit> troops, Job job, object target, PointF destination, PointF center)
        {
            if (troops.Count == 1)
            {
                Assign(troops[0], job, target, WalkableGoal(destination));
                return;
            }
            float length = Distance(destination, center);
            PointF front = length < 1 ? new PointF(1, 0) : new PointF((destination.X - center.X) / length, (destination.Y - center.Y) / length);
            float depth = troops.Exists(u => u.Damage > 0 && !u.Ranged) && troops.Exists(u => u.Damage > 0 && u.Ranged) ? 18 : 0;
            depth = AssignRank(troops.FindAll(u => u.Damage > 0 && !u.Ranged), destination, front, depth, job, target);
            depth = AssignRank(troops.FindAll(u => u.Ranged), destination, front, depth, job, target);
            AssignRank(troops.FindAll(u => u.Damage == 0), destination, front, depth, Job.Move, null);
        }

        float AssignRank(List<Unit> rank, PointF p, PointF front, float depth, Job job, object target)
        {
            const int lineWidth = 5;
            rank.Sort((a, b) => (a.Pos.Y * front.X - a.Pos.X * front.Y).CompareTo(b.Pos.Y * front.X - b.Pos.X * front.Y));
            for (int i = 0; i < rank.Count; i++)
            {
                int row = i / lineWidth, inRow = Math.Min(lineWidth, rank.Count - row * lineWidth);
                float side = (i % lineWidth - (inRow - 1) * .5f) * 23, forward = depth - row * 24;
                PointF slot = Plus(p, front.X * forward - front.Y * side, front.Y * forward + front.X * side);
                Assign(rank[i], job, target, WalkableGoal(slot));
            }
            return rank.Count == 0 ? depth : depth - ((rank.Count - 1) / lineWidth) * 24 - 39;
        }

        static void Idle(Unit u)
        {
            Assign(u, Job.Idle, null, u.Pos);
            u.Anchor = u.Pos;
        }

        static void Assign(Unit u, Job job, object target, PointF p, bool keepSupport = false)
        {
            u.Job = job;
            u.AutoTask = false;
            u.Target = target;
            u.Engaged = null;
            u.LootTarget = null;
            if (!keepSupport)
            {
                u.SupportSquad = null;
                u.SupportMoveOrder = false;
                u.SupportHoldOrder = false;
                u.RescueResumeJob = Job.Idle;
                u.RescueResumeAlly = null;
            }
            if (job != Job.Return) u.ReturnSquad = null;
            if (job == Job.AttackMove) u.Anchor = u.Pos;
            u.TargetPoint = p;
            u.PathCell = -1;
            u.SeekAt = 0;
            u.RepathAt = 0;
            u.Work = 0;
            u.Route.Clear();
        }

        public void StartWave()
        {
            if (Phase != Phase.Ready) return;
            if (Arena != null) { BeginArena(); return; }
            if (IsSkirmish) { BeginSkirmish(); return; }
            Wave++;
            Phase = Phase.Raid;
            spawnClock = 0;
            spawned = 0;
            if (StageIndex == 0 && Wave == ReportedWave) WaveSevenReport = new WaveBattleReport(this, false);
            int total = StageIndex == 0 ? WaveEnemyCount(Wave) : 6 + StageIndex * 4 + Wave * (StageIndex + 2) + (Wave == StageWaves ? 3 : 0);
            for (int i = 0; i < total; i++)
                reinforcements.Enqueue(WaveEnemyRole(Wave + StageIndex * 2, i));
            Alert("第 " + Wave + " 波 · " + Field.EntranceNames[ActiveEntrance] + (SplitAttack(Wave) ? "与" + Field.EntranceNames[SecondEntrance] : "来袭"));
            Record("第 " + Wave + " 波敌军开始进攻。");
            EventSound = "raid";
        }

        public void Tick(float dt)
        {
            if (Phase == Phase.Won || Phase == Phase.Lost) return;
            routeBudget = RoutesPerTick;
            Elapsed += dt;
            NoticeTime -= dt;
            UpdateResearch(dt);
            UpdateConstruction(dt);
            UpdateResourceNodes(dt);
            if (Phase == Phase.Ready)
            {
                Countdown -= dt;
                if (Countdown <= 0) StartWave();
            }
            if (Arena != null) UpdateArena(dt);
            else if (IsSkirmish) UpdateRival(dt);
            if (Phase == Phase.Raid && reinforcements.Count > 0)
            {
                spawnClock -= dt;
                if (spawnClock <= 0)
                {
                    int entrance = RaidEntrance(Wave, spawned);
                    PointF p = Field.Entrances[entrance];
                    bool fromTop = p.Y < 35;
                    PointF spawn = Plus(p, fromTop ? NextRandom(53) - 26 : NextRandom(13), fromTop ? NextRandom(9) : NextRandom(67) - 33);
                    if (StageIndex > 0) spawn = new PointF(Limit(spawn.X, Width), Limit(spawn.Y, Height));
                    Unit enemy = AddUnit(reinforcements.Dequeue(), spawn);
                    if (StageIndex == 0 && Wave == ReportedWave) enemy.RaidOrigin = entrance + 1;
                    spawnClock = Math.Max(.48f, 1.13f - Wave * .077f);
                    spawned++;
                }
            }

            foreach (Unit u in Units) u.PreviousPos = u.Pos;
            foreach (Unit u in Units)
            {
                if (u.Dead) continue;
                u.Moving = false;
                u.Hit = Math.Max(0, u.Hit - dt);
                u.Swing = Math.Max(0, u.Swing - dt);
                u.Cooldown -= dt;
                if (u.InClinic != null) UpdatePatient(u, dt);
                else if (u.Down)
                {
                    if (u.Carrier != null) u.Pos = u.Carrier.Pos;
                    else if ((u.Bleed -= dt) <= 0) LoseUnit(u);
                }
                else if (u.Enemy) UpdateEnemy(u, dt);
                else UpdateFriendly(u, dt);
            }
            foreach (Building b in Buildings)
            {
                b.Hit = Math.Max(0, b.Hit - dt);
                if (!b.Enemy && b.Alive && b.Ready && (b.Type == BuildingType.Farm || b.Type == BuildingType.Grove)) GrowCrops(b, dt);
                if (!b.Enemy && b.Training.Count > 0) UpdateTraining(b, dt);
                if (!b.Alive || !b.Ready || (b.Type != BuildingType.Tower && b.Type != BuildingType.Pulse)) continue;
                b.Cooldown -= dt;
                if (b.Cooldown > 0) continue;
                bool pulse = b.Type == BuildingType.Pulse;
                float radius = pulse ? 224 : 197;
                Unit target = NearestUnit(b.Pos, u => u.Active && AreHostile(u.Side, b.Side) && DistanceSquared(u.Pos, b.Pos) < radius * radius);
                if (target != null)
                {
                    b.Cooldown = pulse ? .65f : .96f;
                    bool hostile = AreHostile(0, b.Side);
                    AddEffect(Plus(b.Pos, 0, -56), Plus(target.Pos, 0, -11), .24f, pulse ? EffectKind.Pulse : EffectKind.Arrow, enemy: hostile);
                    AddEffect(b.Pos, Plus(target.Pos, 0, -11), .41f, EffectKind.Sparks, enemy: hostile, delay: .18f);
                    Hurt(target, pulse ? 57 : b.Enemy ? 22 : 24 + (int)Age * 4);
                }
            }
            Separate();
            Units.RemoveAll(u => u.Dead);
            for (int i = Effects.Count - 1; i >= 0; i--)
            {
                Effect effect = Effects[i];
                effect.Life -= dt;
                if (effect.Life <= 0) Effects.RemoveAt(i);
                else Effects[i] = effect;
            }
            if (Arena != null) SettleArena();
            else if (!Hall.Alive)
            {
                FinishWaveSeven(false);
                Phase = Phase.Lost;
                EventSound = "raid";
            }
            else if (IsSkirmish) SettleSkirmish();
            else if (Phase == Phase.Raid && reinforcements.Count == 0 && !Units.Exists(u => u.Enemy && !u.Dead))
            {
                FinishWaveSeven(true);
                EventSound = "complete";
                if (Wave == StageWaves) { Phase = Phase.Won; return; }
                int wood = Store(Resource.Wood, 26 + Wave * 8), stone = Store(Resource.Stone, 12 + Wave * 5), food = Store(Resource.Food, 24 + Wave * 6);
                Phase = Phase.Ready;
                Countdown = WaveBreakSeconds;
                Alert("击退第 " + Wave + " 波" + (wood + stone + food == 0 ? " · 库存已满" : " · 补给已送达"));
                Record("获得补给：木材 " + wood + "、石料 " + stone + "、粮食 " + food + "。");
            }
        }

        void UpdateFriendly(Unit u, float dt)
        {
            if (u.Job != Job.Idle && u.Job != Job.Pickup && u.Passenger == null && u.Role != Role.Worker)
                LootAutomatically(u, dt, false);
            switch (u.Job)
            {
                case Job.Move:
                case Job.Return:
                    if (u.Job == Job.Return && u.Role == Role.Engineer && u.SupportSquad != null)
                    {
                        SupportEngineer(u, dt);
                        break;
                    }
                    if (u.Role == Role.Medic)
                    {
                        if (u.Job == Job.Move && CheckAdvancedRescue(u)) break;
                        Aid(u, null);
                    }
                    bool rejoining = u.Job == Job.Return && u.ReturnSquad != null && ReturnToSquad(u, dt);
                    if (!rejoining && Approach(u, u.TargetPoint, 6, dt)) Idle(u);
                    else if (u.Damage > 0 && u.Cooldown <= 0)
                    {
                        Unit threat = FindOpponent(u, u.Reach, u.Pos, u.Reach);
                        if (threat != null) Attack(u, threat, null);
                    }
                    break;
                case Job.Gather: Gather(u, dt); break;
                case Job.Repair: RepairBuilding(u, dt); break;
                case Job.Replant: TendRenewal(u, dt); break;
                case Job.Farm: TendField(u, dt); break;
                case Job.Pickup: PickUp(u, dt); break;
                case Job.Rescue: Rescue(u, dt); break;
                case Job.Escort: Escort(u, dt); break;
                case Job.SquadSupport:
                    if (u.Role == Role.Engineer) SupportEngineer(u, dt);
                    else SupportSquad(u, dt);
                    break;
                case Job.Hold: HoldPosition(u, dt); break;
                case Job.Carry:
                case Job.Treat: GoToClinic(u, dt); break;
                case Job.Attack:
                case Job.AttackMove:
                    AdvanceAttack(u, dt);
                    break;
                default:
                    if (u.Role == Role.Medic) { Triage(u, dt); break; }
                    if (u.Role == Role.Engineer) { SeekRepair(u); break; }
                    if (u.Role == Role.Worker)
                    {
                        if (u.Cargo > 0) DepositCargo(u, dt);
                        else TryAutomaticWork(u);
                    }
                    if (u.Damage == 0) break;
                    float patrol = u.Ranged ? Math.Max(176, u.Reach + 18) : 124;
                    Unit target = Seek(u, patrol + 30, u.Anchor, patrol);
                    if (target != null)
                    {
                        LootAutomatically(u, dt, false);
                        if (Fight(u, target, u.Anchor, patrol, dt)) break;
                    }
                    else if (LootAutomatically(u, dt, true)) break;
                    if (Distance(u.Pos, u.Anchor) > 9) Approach(u, u.Anchor, 7, dt);
                    break;
            }
        }

        void AdvanceAttack(Unit u, float dt)
        {
            Unit target = u.Target as Unit;
            Building site = u.Target as Building;
            if (site != null && site.Alive && AreHostile(u.Side, site.Side))
            {
                float reach = site.Radius + u.Reach + 6;
                if (DistanceSquared(u.Pos, site.Pos) > reach * reach)
                {
                    Unit threat = Seek(u, u.Reach, u.Pos, u.Reach);
                    if (threat != null) Attack(u, threat, null);
                }
                if (Approach(u, site.Pos, reach, dt)) Attack(u, null, site);
                return;
            }
            if (target != null && target.Active && AreHostile(u.Side, target.Side))
            {
                if (DistanceSquared(u.Pos, target.Pos) <= u.Reach * u.Reach) { Attack(u, target, null); return; }
                Unit immediate = Seek(u, u.Reach + 16, u.Pos, u.Reach + 16);
                if (immediate != null && DistanceSquared(u.Pos, immediate.Pos) <= u.Reach * u.Reach) { Attack(u, immediate, null); return; }
                if (Approach(u, target.Pos, u.Reach, dt)) Attack(u, target, null);
                return;
            }
            if (u.Target != null)
            {
                u.Target = null;
                u.SeekAt = 0;
                u.Engaged = null;
            }
            float scan = u.Ranged ? Math.Max(187, u.Reach + 24) : 166;
            Unit opponent = u.Job == Job.Attack ? Seek(u, scan + 48, u.TargetPoint, 240) : Seek(u, scan, u.Pos, scan);
            PointF retreatCenter = u.Job == Job.AttackMove ? u.Pos : u.TargetPoint;
            if (opponent != null && Fight(u, opponent, retreatCenter, u.Job == Job.AttackMove ? 40 : 240, dt)) return;
            if (IsSkirmish)
            {
                Building objective = NearbyEnemyBuilding(u, scan);
                if (objective != null)
                {
                    if (Approach(u, objective.Pos, objective.Radius + u.Reach + 6, dt)) { Attack(u, null, objective); return; }
                    if (u.Moving) return;
                }
            }
            if (Approach(u, u.TargetPoint, 6, dt)) Idle(u);
        }

        Building NearbyEnemyBuilding(Unit unit, float scan)
        {
            Building nearest = null;
            float best = scan * scan;
            foreach (Building site in Buildings)
            {
                if (!site.Alive || !AreHostile(unit.Side, site.Side) || !WithinAttackRoute(unit, site.Pos)) continue;
                float distance = DistanceSquared(unit.Pos, site.Pos);
                if (distance >= best) continue;
                nearest = site;
                best = distance;
            }
            return nearest;
        }

        void HoldPosition(Unit unit, float dt)
        {
            float radius = unit.Ranged ? Math.Max(unit.Reach + 18, 94) : 84;
            if (DistanceSquared(unit.Pos, unit.TargetPoint) <= radius * radius)
            {
                Unit target = Seek(unit, radius + 28, unit.TargetPoint, radius);
                if (target != null && Fight(unit, target, unit.TargetPoint, radius, dt)) return;
            }
            Approach(unit, unit.TargetPoint, 7, dt);
        }

        bool Fight(Unit unit, Unit target, PointF center, float leash, float dt)
        {
            float distance = Distance(unit.Pos, target.Pos);
            if (unit.Ranged && !target.Ranged && unit.Cooldown > .15f && distance > .1f && distance < 49)
            {
                float scale = 14 / distance;
                PointF back = Plus(unit.Pos, (unit.Pos.X - target.Pos.X) * scale, (unit.Pos.Y - target.Pos.Y) * scale);
                if (back.X == Limit(back.X, Field.Width) && back.Y == Limit(back.Y, Field.Height) &&
                    DistanceSquared(back, center) <= leash * leash && WithinAttackRoute(unit, back) && ClearSegment(unit.Pos, back))
                {
                    Approach(unit, back, 0, dt);
                    return unit.Moving;
                }
            }
            if (Approach(unit, target.Pos, unit.Reach, dt)) { Attack(unit, target, null); return true; }
            return unit.Moving;
        }

        static bool WithinAttackRoute(Unit unit, PointF point)
        {
            if (unit.Job != Job.AttackMove) return true;
            float dx = unit.TargetPoint.X - unit.Anchor.X, dy = unit.TargetPoint.Y - unit.Anchor.Y;
            float lengthSquared = dx * dx + dy * dy;
            float progress = lengthSquared < 1 ? 0 : Math.Max(0, Math.Min(1,
                ((point.X - unit.Anchor.X) * dx + (point.Y - unit.Anchor.Y) * dy) / lengthSquared));
            return DistanceSquared(point, Plus(unit.Anchor, dx * progress, dy * progress)) <= 146 * 146;
        }

        Unit Seek(Unit u, float distance, PointF center, float leash)
        {
            Unit target = u.Engaged;
            if (target != null && (!target.Active || !AreHostile(u.Side, target.Side) || DistanceSquared(u.Pos, target.Pos) > distance * distance ||
                DistanceSquared(center, target.Pos) > leash * leash || !WithinAttackRoute(u, target.Pos)))
                u.Engaged = target = null;
            if (Elapsed >= u.SeekAt)
            {
                u.SeekAt = Elapsed + .105f + (u.Id % 5) * .016f;
                u.Engaged = target = FindOpponent(u, distance, center, leash);
            }
            return target;
        }

        Unit FindOpponent(Unit u, float distance, PointF center, float leash)
        {
            float searchSquared = distance * distance, leashSquared = leash * leash, reachSquared = u.Reach * u.Reach;
            float bestScore = float.MaxValue;
            int side = u.Side;
            bool enemy = side != 0, bestInRange = false;
            Unit best = null;
            foreach (Unit v in Units)
            {
                if (!v.Active || !AreHostile(side, v.Side)) continue;
                float d = DistanceSquared(u.Pos, v.Pos);
                if (d > searchSquared || DistanceSquared(center, v.Pos) > leashSquared || !WithinAttackRoute(u, v.Pos)) continue;
                bool inRange = d <= reachSquared;
                float score = d;
                if (!enemy)
                {
                    if (bestInRange && !inRange) continue;
                    if (CounterBonus(u.Role, v.Role) > 0) score *= .68f;
                    score += Math.Min(v.Hp, 120) * 4;
                }
                if (score >= bestScore && (enemy || bestInRange == inRange)) continue;
                best = v;
                bestScore = score;
                bestInRange = inRange;
            }
            return best;
        }

        void Gather(Unit u, float dt)
        {
            var d = u.Target as Deposit;
            if (u.Cargo > 0)
            {
                DepositCargo(u, dt);
                return;
            }
            if (d.NeedsReplant) { SwitchResourceJob(u, Job.Replant, d); return; }
            if (d.Stock <= 0)
            {
                if (u.AutoTask) { Idle(u); return; }
                Deposit next = Deposits.Find(other => other.Type == d.Type && other.Stock > 0);
                if (next != null) Assign(u, Job.Gather, next, next.Pos);
                else Idle(u);
                return;
            }
            if (!Approach(u, d.Pos, d.Radius + 18, dt)) return;
            u.Work += dt;
            if (u.Work < 1.85f) return;
            u.Work = 0;
            u.Cargo = Math.Min(d.Stock, 12);
            u.CargoType = d.Type;
            d.Stock -= u.Cargo;
        }

        void DepositCargo(Unit u, float dt)
        {
            Building storage = StorageNear(u.Pos);
            if (!Approach(u, storage.Pos, storage.Radius + 22, dt)) return;
            int stored = Store(u.CargoType, u.Cargo);
            if (stored == 0) return;
            Gathered += stored;
            if (u.FromFarm) FarmFood += stored;
            AddEffect(u.Pos, u.Pos, 1.1f, EffectKind.Text, "+" + stored);
            u.Cargo -= stored;
            if (u.Cargo > 0) return;
            u.FromFarm = false;
            if (u.AutoTask && u.Automation == WorkerMode.Balanced && Elapsed >= u.ReviewWorkAt) Idle(u);
        }

        void Rescue(Unit u, float dt)
        {
            Unit casualty = u.Target as Unit;
            if (casualty == null || !casualty.Down || casualty.Dead || casualty.Carrier != null || casualty.InClinic != null) { ResumeAfterRescue(u); return; }
            Building clinic = ClinicNear(casualty.Pos);
            if (clinic == null) { ResumeAfterRescue(u); return; }
            if (!Approach(u, casualty.Pos, 20, dt)) return;
            casualty.Carrier = u;
            u.Passenger = casualty;
            if (casualty.ReturnSquad == null && u.SupportSquad != null && Array.IndexOf(u.SupportSquad, casualty) >= 0)
            {
                // Older attack orders stored fighters only. Keep the medic as a return point if everyone else is down.
                if (Array.IndexOf(u.SupportSquad, u) < 0)
                {
                    Array.Resize(ref u.SupportSquad, u.SupportSquad.Length + 1);
                    u.SupportSquad[u.SupportSquad.Length - 1] = u;
                }
                SetSquadReturn(casualty, u.SupportSquad, u.TargetPoint);
            }
            Assign(u, Job.Carry, clinic, u.TargetPoint, keepSupport: true);
            Record("伤员正在送往医庐。");
        }

        static void ResumeAfterRescue(Unit unit)
        {
            if (unit.SupportSquad != null) Assign(unit, Job.SquadSupport, null, unit.TargetPoint, keepSupport: true);
            else if (unit.RescueResumeJob != Job.Idle) Assign(unit, unit.RescueResumeJob, unit.RescueResumeAlly, unit.TargetPoint);
            else Idle(unit);
        }

        static void SetSquadReturn(Unit patient, Unit[] roster, PointF rally)
        {
            patient.ReturnSquad = roster;
            patient.ReturnPoint = rally;
        }

        Building ClinicNear(PointF p)
        {
            Building chosen = null;
            float best = float.MaxValue;
            foreach (Building b in Buildings)
            {
                if (b.Enemy || b.Type != BuildingType.Clinic || !b.Alive || !b.Ready) continue;
                float d = Distance(b.Pos, p);
                if (d < best) { chosen = b; best = d; }
            }
            return chosen;
        }

        void GoToClinic(Unit u, float dt)
        {
            Building clinic = u.Target as Building;
            if (clinic == null || !clinic.Alive)
            {
                clinic = ClinicNear(u.Pos);
                if (clinic == null) { Drop(u); ResumeAfterRescue(u); return; }
                Assign(u, u.Job, clinic, u.TargetPoint, keepSupport: true);
            }
            if (!Approach(u, clinic.Pos, clinic.Radius + 22, dt)) return;
            Unit patient = u.Job == Job.Carry ? u.Passenger : u;
            if (patient == null) { ResumeAfterRescue(u); return; }
            patient.Carrier = null;
            u.Passenger = null;
            patient.InClinic = clinic;
            patient.Work = 0;
            patient.Pos = patient.PreviousPos = clinic.Pos;
            if (u != patient) ResumeAfterRescue(u);
            Record(RoleName(patient.Role) + "已抵达医庐，正在治疗。");
        }

        void UpdatePatient(Unit u, float dt)
        {
            Building clinic = u.InClinic;
            if (!clinic.Alive)
            {
                u.InClinic = null;
                u.Pos = u.PreviousPos = WalkableGoal(Plus(clinic.Pos, 0, 47));
                if (!u.Down) Idle(u);
                return;
            }
            if ((u.Work += dt) < (HasTech(Tech.Medicine) ? 5f : 7.5f)) return;
            PointF exit = FindSpawn(clinic);
            if (exit.IsEmpty) return;
            u.Pos = u.PreviousPos = exit;
            u.Down = false;
            u.InClinic = null;
            u.Hp = u.MaxHp;
            Assign(u, Job.Return, null, WalkableGoal(u.ReturnPoint));
            Recovered++;
            Record(RoleName(u.Role) + (u.ReturnSquad == null ? "已康复，正在返回原阵线。" : "已康复，正在追赶原编队。"));
            AddEffect(u.Pos, u.Pos, 1.2f, EffectKind.Text, "归队");
            EventSound = "complete";
        }

        bool ReturnToSquad(Unit unit, float dt)
        {
            Unit closest = null, medic = null;
            float distance = float.MaxValue;
            foreach (Unit teammate in unit.ReturnSquad)
            {
                if (teammate == unit || !CanFollowInSquad(teammate) || teammate.Job == Job.Return) continue;
                if (teammate.Role == Role.Medic) { medic = teammate; continue; }
                float range = DistanceSquared(unit.Pos, teammate.Pos);
                if (range >= distance) continue;
                closest = teammate;
                distance = range;
            }
            Unit lead = closest ?? medic;
            if (lead == null) return false;
            if (Approach(unit, lead.Pos, 26, dt))
            {
                if (lead.Job == Job.Move || (lead.Job == Job.SquadSupport && lead.SupportMoveOrder))
                    Assign(unit, Job.Move, null, lead.TargetPoint);
                else if (unit.Damage > 0 && (lead.Job == Job.Hold || (lead.Job == Job.SquadSupport && lead.SupportHoldOrder)))
                    Assign(unit, Job.Hold, null, lead.TargetPoint);
                else if (unit.Damage > 0 && (lead.Job == Job.Attack || lead.Job == Job.AttackMove))
                    Assign(unit, lead.Job, lead.Target, lead.TargetPoint);
                else Idle(unit);
            }
            return true;
        }

        void UpdateEnemy(Unit u, float dt)
        {
            if (IsSkirmish && u.Job == Job.Hold) { HoldPosition(u, dt); return; }
            float aggro = u.Role == Role.Siege ? 80 : u.Reach + 68;
            Unit target = Seek(u, aggro, u.Pos, aggro);
            if (target != null)
            {
                if (Approach(u, target.Pos, u.Reach, dt)) Attack(u, target, null);
                if (u.Moving || Distance(u.Pos, target.Pos) <= u.Reach) return;
            }
            if (IsSkirmish && Arena == null && u.Job == Job.Attack && AdvanceRivalRoute(u, dt)) return;
            Building order = u.Target as Building;
            Building building = order != null && order.Alive && AreHostile(u.Side, order.Side) ? order :
                Arena == null ? Hall : ArenaTarget(u.Side, u.Pos);
            float best = float.MaxValue;
            foreach (Building b in Buildings)
            {
                if (!b.Alive || !AreHostile(u.Side, b.Side)) continue;
                float d = Distance(b.Pos, u.Pos) - b.Radius;
                bool defense = b.Type == BuildingType.Tower || b.Type == BuildingType.Pulse;
                float interest = u.Role == Role.Siege && defense ? 180 : defense ? 82 : b.Type == BuildingType.Wall ? 52 : 27;
                if (d < interest && d < best)
                {
                    best = d;
                    building = b;
                }
            }
            if (building != null && Approach(u, building.Pos, building.Radius + u.Reach + 6, dt)) Attack(u, null, building);
        }

        Unit NearestUnit(PointF from, Predicate<Unit> predicate)
        {
            Unit best = null;
            float distance = float.MaxValue;
            foreach (Unit u in Units)
            {
                if (!predicate(u)) continue;
                float d = DistanceSquared(from, u.Pos);
                if (d < distance) { best = u; distance = d; }
            }
            return best;
        }

        static int CounterBonus(Role attacker, Role target)
        {
            if (attacker == Role.Pikeman && target == Role.Brute) return 14;
            if (attacker == Role.Crossbowman && target == Role.Siege) return 12;
            return 0;
        }

        void Attack(Unit attacker, Unit target, Building building)
        {
            if (attacker.Cooldown > 0 || !AreHostile(attacker.Side, target == null ? building.Side : target.Side)) return;
            attacker.Cooldown = attacker.Role == Role.Crossbowman ? 1.45f : attacker.Ranged ? 1.05f : .86f;
            attacker.Swing = .24f;
            PointF aimed = target == null ? building.Pos : target.Pos;
            attacker.Facing = aimed.X > attacker.Pos.X ? 1 : -1;
            PointF origin = Plus(attacker.Pos, 0, -17), impact = Plus(aimed, 0, target == null ? -21 : -15);
            bool hostile = AreHostile(0, attacker.Side);
            if (attacker.Ranged) AddEffect(origin, impact, .24f, attacker.EquipmentEra == (int)Era.Future || attacker.Role == Role.Siege ? EffectKind.Pulse : EffectKind.Arrow, enemy: hostile);
            else AddEffect(origin, impact, .24f, EffectKind.Slash, enemy: hostile);
            AddEffect(origin, impact, .38f, EffectKind.Sparks, enemy: hostile, delay: attacker.Ranged ? .18f : .04f);
            if (target != null) Hurt(target, attacker.Damage + CounterBonus(attacker.Role, target.Role), attacker);
            else
            {
                int hpBefore = building.Hp;
                building.Hp = Math.Max(0, building.Hp - attacker.Damage * (attacker.Role == Role.Siege ? 2 : 1));
                if (building == Hall && attacker.Enemy && Wave == ReportedWave && Phase == Phase.Raid && WaveSevenReport != null)
                    WaveSevenReport.HallHit(attacker, hpBefore - building.Hp, !building.Alive);
                building.Hit = .18f;
                if (!building.Alive)
                {
                    RebuildNav();
                    AddEffect(aimed, aimed, .78f, EffectKind.Dust);
                    string name = BuildingName(building);
                    Record(name + "被摧毁了。");
                    Alert(name + "被摧毁");
                }
            }
        }

        void Drop(Unit u)
        {
            if (u.Passenger == null) return;
            u.Passenger.Carrier = null;
            u.Passenger.Pos = u.Passenger.PreviousPos = WalkableGoal(Plus(u.Pos, -15, 8));
            u.Passenger = null;
        }

        void Hurt(Unit u, int damage, Unit attacker = null)
        {
            if (!u.Active) return;
            if (u.Armor != null) damage = Math.Max(1, damage - u.Armor.Tier);
            u.Hp = Math.Max(0, u.Hp - damage);
            u.Hit = .18f;
            if (u.Enemy && attacker != null && !attacker.Enemy) AwardExperience(attacker, u.Hp > 0 ? 2 : 12);
            if (u.Hp > 0) return;
            if (u.Enemy)
            {
                AddEffect(u.Pos, u.Pos, .45f, EffectKind.Dust);
                u.Dead = true;
                if (AreHostile(0, u.Side)) Defeated++;
                DropEquipment(u);
                return;
            }
            Drop(u);
            u.ReturnPoint = u.Pos;
            u.Down = true;
            AddEffect(u.Pos, u.Pos, .48f, EffectKind.Dust);
            u.Bleed = 56;
            u.Cargo = 0;
            u.FromFarm = false;
            Idle(u);
            u.ReturnSquad = u.MarchSquad;
            Record(RoleName(u.Role) + "倒地，等待救援。");
        }

        void LoseUnit(Unit unit)
        {
            LostUnits++;
            unit.Dead = true;
            unit.MarchSquad = null;
            unit.ReturnSquad = null;
            if (unit.Weapon != null) { unit.Weapon.Pos = WalkableGoal(unit.Pos); GroundEquipment.Add(unit.Weapon); }
            if (unit.Armor != null) { unit.Armor.Pos = WalkableGoal(Plus(unit.Pos, 17, 0)); GroundEquipment.Add(unit.Armor); }
            Record(RoleName(unit.Role) + "未能及时获救。");
        }

        void AddEffect(PointF from, PointF to, float duration, EffectKind kind, string caption = null, bool enemy = false, float delay = 0)
        {
            Effects.Add(new Effect { From = from, To = to, Duration = duration, Life = duration + delay, Kind = kind, Caption = caption, Enemy = enemy });
        }

        bool Obstacle(PointF p)
        {
            if (Field.Blocks(p)) return true;
            List<ObstacleCircle> list = nearby[Index(p)];
            if (list != null)
                foreach (var circle in list) if (DistanceSquared(p, circle.Center) < circle.RadiusSquared) return true;
            return false;
        }

        void RebuildNav()
        {
            foreach (var list in nearby) if (list != null) list.Clear();
            foreach (Building b in Buildings) if (b.Alive) AddObstacle(b.Pos, b.Radius + 5);
            foreach (Deposit d in Deposits) AddObstacle(d.Pos, d.Radius + 2);
            int cells = NavColumns * NavRows;
            for (int i = 0; i < cells; i++) blocked[i] = Obstacle(Center(i));
            revision++;
        }

        void AddObstacle(PointF p, float radius)
        {
            int columns = NavColumns;
            int left = Math.Max(0, (int)((p.X - radius) / Cell)), right = Math.Min(columns - 1, (int)((p.X + radius) / Cell));
            int top = Math.Max(0, (int)((p.Y - radius) / Cell)), bottom = Math.Min(NavRows - 1, (int)((p.Y + radius) / Cell));
            var circle = new ObstacleCircle { Center = p, RadiusSquared = radius * radius };
            for (int y = top; y <= bottom; y++) for (int x = left; x <= right; x++)
            {
                int i = x + columns * y;
                if (nearby[i] == null) nearby[i] = new List<ObstacleCircle>(3);
                nearby[i].Add(circle);
            }
        }

        PointF WalkableGoal(PointF p)
        {
            p = new PointF(Limit(p.X, Field.Width), Limit(p.Y, Field.Height));
            if (!blocked[Index(p)] && !Obstacle(p)) return p;
            float best = float.MaxValue;
            int index = Index(p);
            int cells = NavColumns * NavRows;
            for (int i = 0; i < cells; i++)
            {
                if (blocked[i]) continue;
                float distance = DistanceSquared(Center(i), p);
                if (distance < best) { index = i; best = distance; }
            }
            return Center(index);
        }

        bool ClearSegment(PointF from, PointF to)
        {
            float d = Distance(from, to);
            for (float along = 7; along < d; along += 7)
            {
                float f = along / d;
                if (Obstacle(new PointF(from.X + (to.X - from.X) * f, from.Y + (to.Y - from.Y) * f))) return false;
            }
            return !Obstacle(to);
        }

        bool Approach(Unit u, PointF target, float reach, float dt)
        {
            float distance = Distance(u.Pos, target);
            if (distance <= reach + .25f) return true;
            float ratio = Math.Max(0, distance - Math.Max(0, reach - 3)) / distance;
            PointF goal = new PointF(u.Pos.X + (target.X - u.Pos.X) * ratio, u.Pos.Y + (target.Y - u.Pos.Y) * ratio);
            if (ClearSegment(u.Pos, goal))
            {
                u.Route.Clear();
                u.PathCell = -1;
                Advance(u, goal, dt);
                return Distance(u.Pos, target) <= reach + .25f;
            }
            int targetCell = Index(target);
            bool outdated = u.PathVersion != revision;
            if (outdated) u.Route.Clear();
            if (routeBudget > 0 && (outdated || Elapsed >= u.RepathAt && (u.Route.Count == 0 || targetCell != u.PathCell || Math.Abs(reach - u.PathReach) > 4 || DistanceSquared(target, u.PathGoal) > 21 * 21)))
            {
                routeBudget--;
                u.PathCell = targetCell;
                u.PathVersion = revision;
                u.PathGoal = target;
                u.PathReach = reach;
                FindRoute(u, target, reach);
                u.RepathAt = Elapsed + (u.Route.Count > 0 ? .15f : .42f) + u.Id % 4 * .019f;
            }
            if (u.Route.Count > 0)
            {
                PointF next = u.Route.Peek();
                if (u.Route.Count > 1 && DistanceSquared(u.Pos, next) <= Cell * Cell)
                {
                    var waypoints = u.Route.GetEnumerator();
                    waypoints.MoveNext();
                    waypoints.MoveNext();
                    PointF following = waypoints.Current;
                    if (ClearSegment(u.Pos, following))
                    {
                        u.Route.Dequeue();
                        next = following;
                    }
                }
                if (Advance(u, next, dt)) u.Route.Dequeue();
            }
            return Distance(u.Pos, target) <= reach + .25f;
        }

        bool Advance(Unit u, PointF to, float dt)
        {
            float d = Distance(u.Pos, to);
            if (d < .05f) return true;
            float carrySpeed = u.Passenger == null ? 1 : u.Role == Role.Medic ? .96f : .81f;
            float pace = u.Role == Role.Engineer && u.Job == Job.Return && u.SupportSquad != null ? 1.35f : carrySpeed;
            float move = Math.Min(d, dt * u.Speed * pace);
            if (Math.Abs(to.X - u.Pos.X) > 1.3f) u.Facing = to.X > u.Pos.X ? 1 : -1;
            u.Pos = Plus(u.Pos, (to.X - u.Pos.X) * move / d, (to.Y - u.Pos.Y) * move / d);
            u.Moving = true;
            u.Stride += move * .27f;
            return d - move < .1f;
        }

        void FindRoute(Unit u, PointF target, float reach)
        {
            u.Route.Clear();
            int start = Index(u.Pos), best = start;
            float bestDistance = DistanceSquared(Center(start), target), stop = Math.Max(24, reach - 3);
            searching++;
            heapCount = 0;
            QueueCell(start, -1, 0, target);
            while (heapCount > 0)
            {
                int current = PopCell();
                float dist = DistanceSquared(Center(current), target);
                if (dist < bestDistance) { bestDistance = dist; best = current; }
                if (dist <= stop * stop && !blocked[current]) { best = current; break; }
                int x = current % NavColumns, y = current / NavColumns;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= NavColumns || ny < 0 || ny >= NavRows) continue;
                    int next = nx + ny * NavColumns;
                    if (blocked[next] || (dx != 0 && dy != 0 && (blocked[x + ny * NavColumns] || blocked[nx + y * NavColumns]))) continue;
                    float cost = costs[current] + (dx == 0 || dy == 0 ? 32 : 45.25f);
                    if (seen[next] == searching && (openSlot[next] == 0 || cost >= costs[next])) continue;
                    QueueCell(next, current, cost, target);
                }
            }
            int steps = 0;
            for (int i = best; i != start && i >= 0; i = cameFrom[i]) path[steps++] = i;
            while (steps > 0) u.Route.Enqueue(Center(path[--steps]));
        }

        void QueueCell(int cell, int parent, float cost, PointF target)
        {
            int slot = seen[cell] == searching ? openSlot[cell] : ++heapCount;
            seen[cell] = searching;
            cameFrom[cell] = parent;
            costs[cell] = cost;
            float priority = priorities[cell] = cost + Distance(Center(cell), target);
            while (slot > 1 && priority < priorities[heap[slot / 2]])
            {
                int previous = heap[slot / 2];
                heap[slot] = previous;
                openSlot[previous] = slot;
                slot /= 2;
            }
            heap[slot] = cell;
            openSlot[cell] = slot;
        }

        int PopCell()
        {
            int first = heap[1], tail = heap[heapCount--], slot = 1;
            while (slot * 2 <= heapCount)
            {
                int child = slot * 2;
                if (child < heapCount && priorities[heap[child + 1]] < priorities[heap[child]]) child++;
                if (priorities[tail] <= priorities[heap[child]]) break;
                int next = heap[child];
                heap[slot] = next;
                openSlot[next] = slot;
                slot = child;
            }
            heap[slot] = tail;
            openSlot[tail] = slot;
            openSlot[first] = 0;
            return first;
        }

        void Separate()
        {
            for (int i = 0; i < Units.Count; i++)
            {
                Unit a = Units[i];
                if (!a.Active) continue;
                for (int j = i + 1; j < Units.Count; j++)
                {
                    Unit b = Units[j];
                    if (!b.Active || a.Side != b.Side) continue;
                    float squared = DistanceSquared(a.Pos, b.Pos);
                    float minDistance = a.Radius + b.Radius - 2;
                    if (squared >= minDistance * minDistance) continue;
                    float d = (float)Math.Sqrt(squared);
                    float x = d < .01f ? 1 : (b.Pos.X - a.Pos.X) / d;
                    float y = d < .01f ? 0 : (b.Pos.Y - a.Pos.Y) / d;
                    float push = Math.Min(1.18f, (minDistance - d) * .49f);
                    PointF left = Plus(a.Pos, -x * push, -y * push);
                    PointF right = Plus(b.Pos, x * push, y * push);
                    if (left.X > 9 && left.Y > 9 && !Obstacle(left)) a.Pos = left;
                    if (right.X < Field.Width - 8 && right.Y < Field.Height - 8 && !Obstacle(right)) b.Pos = right;
                }
            }
        }
    }
}
