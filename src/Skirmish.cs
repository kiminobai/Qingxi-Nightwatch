using System;
using System.Drawing;
using System.Runtime.Serialization;

namespace Qingxi
{
    [DataContract]
    sealed class RivalBase
    {
        [DataMember] public Building Headquarters, Warehouse, Barracks;
        [DataMember] public float Supply, NextTraining, NextRaid, NextDefenseCheck;
        [DataMember] public int Recruited, Raids;
        [DataMember] public bool Defending;
        [DataMember(EmitDefaultValue = false)] public bool Eliminated;
    }

    partial class Battle
    {
        public RivalBase Rival { get; private set; }

        void SetUpSkirmish()
        {
            SkirmishLayout layout = Field.Skirmish;
            Countdown = 52;
            Age = Era.Workshop;
            technologies[(int)Tech.Workshop] = true;
            Bank[0] = 215; Bank[1] = 115; Bank[2] = 158;
            AddBuilding(BuildingType.Barracks, layout.PlayerBarracks, true);
            if (Field.Classic) AddClassicDeposits();
            else if (StageIndex != Battlefield.SkirmishStage) AddOutpostDeposits();
            else
            {
                AddDeposit(Resource.Wood, 306, 216, 480, 31);
                AddDeposit(Resource.Wood, 632, 196, 420, 31);
                AddDeposit(Resource.Stone, 344, 703, 370, 25);
                AddDeposit(Resource.Food, 639, 541, 485, 28);
                AddDeposit(Resource.Stone, 1041, 498, 410, 26);
                AddDeposit(Resource.Wood, 1331, 171, 465, 29);
                AddDeposit(Resource.Food, 1320, 765, 400, 28);
            }

            Rival = new RivalBase
            {
                Headquarters = AddRivalBuilding(BuildingType.Hall, layout.Headquarters, 1160),
                Warehouse = AddRivalBuilding(BuildingType.Warehouse, layout.Warehouse, 420),
                Barracks = AddRivalBuilding(BuildingType.Barracks, layout.Barracks, 560),
                Supply = 70, NextTraining = 7, NextRaid = 57
            };
            for (int i = 0; i < layout.Towers.Length; i++)
                AddRivalBuilding(BuildingType.Tower, layout.Towers[i], i == layout.Towers.Length - 1 ? 290 : 260);
            RebuildNav();

            AddSkirmishAlly(Role.Worker, -92, -40);
            AddSkirmishAlly(Role.Worker, -101, -8);
            AddSkirmishAlly(Role.Worker, -106, 22);
            AddSkirmishAlly(Role.Worker, -91, 52);
            AddSkirmishAlly(Role.Worker, -69, 78);
            AddSkirmishAlly(Role.Guard, 104, -106);
            AddSkirmishAlly(Role.Guard, 126, -69);
            AddSkirmishAlly(Role.Guard, 96, 33);
            AddSkirmishAlly(Role.Pikeman, 109, -35);
            AddSkirmishAlly(Role.Pikeman, 118, 9);
            AddSkirmishAlly(Role.Archer, 83, -69);
            AddSkirmishAlly(Role.Archer, 68, -18);
            AddSkirmishAlly(Role.Crossbowman, 72, 40);
            AddSkirmishAlly(Role.Medic, 45, 84);

            AddRivalGuard(Role.Raider, 0, -28);
            AddRivalGuard(Role.Skirmisher, 0, 25);
            AddRivalGuard(Role.Brute, 0, -4);
            AddRivalGuard(Role.Raider, 1, -25);
            AddRivalGuard(Role.Skirmisher, 1, 0);
            AddRivalGuard(Role.Raider, 1, 25);
            Record(Field.Name + "进入攻防对抗。敌军基地有两条进攻路线。");
        }

        void AddSkirmishAlly(Role role, float x, float y)
        {
            AddUnit(role, WalkableGoal(Plus(Hall.Pos, x, y)));
        }

        void AddRivalGuard(Role role, int lane, float offset)
        {
            PointF position = WalkableGoal(Plus(RivalPostSite(lane).Pos, -71, offset));
            PostRival(AddUnit(role, position), lane);
        }

        Building AddRivalBuilding(BuildingType type, PointF point, int health)
        {
            Building site = AddBuilding(type, point, true);
            site.Enemy = true;
            site.Hp = site.MaxHp = health;
            return site;
        }

        void PostRival(Unit unit, int lane)
        {
            Building area = RivalPostSite(lane);
            PointF post = Plus(area.Alive ? area.Pos : Rival.Headquarters.Pos, -78, (unit.Id % 4 - 1.5f) * 22);
            Assign(unit, Job.Hold, null, WalkableGoal(post));
        }

        Building RivalPostSite(int lane) { return lane == Field.Skirmish.WarehouseLane ? Rival.Warehouse : Rival.Barracks; }

        bool AdvanceRivalRoute(Unit unit, float dt)
        {
            if (unit.RaidOrigin <= 0 || unit.RaidOrigin > Field.Skirmish.Routes.Length || unit.RaidStep >= 2) return false;
            SkirmishRoute route = Field.Skirmish.Routes[unit.RaidOrigin - 1];
            if (unit.Pos.X <= route.Exit.X + 14)
            {
                unit.RaidStep = 2;
                return false;
            }
            if (unit.RaidStep == 0)
            {
                bool insideRoute = unit.Pos.X <= route.Entry.X && Math.Abs(unit.Pos.Y - route.Entry.Y) <= 26;
                if (!insideRoute && !Approach(unit, route.Entry, 15, dt)) return true;
                unit.RaidStep = 1;
            }
            if (!Approach(unit, route.Exit, 12, dt)) return true;
            unit.RaidStep = 2;
            return false;
        }

        void BeginSkirmish()
        {
            Phase = Phase.Raid;
            Countdown = 0;
            Rival.NextRaid = Elapsed + 5;
            Alert("攻防对抗开始 · 敌军准备出击");
            Record("攻破敌军指挥所即可获胜。");
            EventSound = "raid";
        }

        void UpdateRival(float dt)
        {
            int rivalLine = Field.Skirmish.RivalLine;
            if (!Rival.Headquarters.Alive) return;
            Rival.Supply = Math.Min(160, Rival.Supply + dt * (Rival.Warehouse.Alive ? 3.15f : .9f));
            if (Elapsed >= Rival.NextTraining && Rival.Barracks.Alive) TrainRival();

            if (Elapsed >= Rival.NextDefenseCheck)
            {
                Rival.NextDefenseCheck = Elapsed + 2.5f;
                Building threat = ThreatenedRivalBuilding();
                Rival.Defending = threat != null;
                if (Rival.Defending)
                    foreach (Unit unit in Units)
                        if (unit.Enemy && unit.Active && unit.Pos.X > rivalLine - 30 &&
                            (threat == Rival.Headquarters || DistanceSquared(unit.Pos, threat.Pos) < 405 * 405))
                        {
                            PointF post = Plus(threat.Pos, -76 - unit.Id % 3 * 23, (unit.Id % 7 - 3) * 23);
                            if (unit.Job != Job.Hold || DistanceSquared(unit.TargetPoint, post) > 42 * 42)
                                Assign(unit, Job.Hold, null, WalkableGoal(post));
                        }
            }

            if (Phase == Phase.Ready || Elapsed < Rival.NextRaid) return;
            Rival.NextRaid = Elapsed + 7;
            if (Rival.Defending) return;
            var reserve = Units.FindAll(u => u.Enemy && u.Active && u.Job == Job.Hold && u.Pos.X > rivalLine - 18);
            int strength = Math.Min(7, reserve.Count - 3);
            if (strength < 3) return;
            int flank = Rival.Raids % Field.Skirmish.Routes.Length;
            Building target = ChooseRaidTarget(flank);
            PointF pass = Field.Skirmish.Routes[flank].Entry;
            reserve.Sort((a, b) => DistanceSquared(a.Pos, pass).CompareTo(DistanceSquared(b.Pos, pass)));
            for (int i = 0; i < strength; i++)
            {
                Assign(reserve[i], Job.Attack, target, target.Pos);
                reserve[i].RaidOrigin = flank + 1;
                reserve[i].RaidStep = 0;
            }
            Rival.Raids++;
            Rival.NextRaid = Elapsed + 34;
            string notice = "敌军从" + Field.PassName(flank) + "方向反攻 · " + BuildingName(target.Type);
            Record(notice);
            Alert(notice);
            EventSound = "raid";
        }

        Building ThreatenedRivalBuilding()
        {
            if (MilitaryNear(Rival.Headquarters, 265)) return Rival.Headquarters;
            if (MilitaryNear(Rival.Barracks, 155)) return Rival.Barracks;
            return MilitaryNear(Rival.Warehouse, 155) ? Rival.Warehouse : null;
        }

        bool MilitaryNear(Building building, float range)
        {
            return building.Alive && Units.Exists(unit => !unit.Enemy && unit.Active && unit.Damage > 0 &&
                DistanceSquared(unit.Pos, building.Pos) <= range * range);
        }

        void TrainRival()
        {
            Rival.NextTraining = Elapsed + 2;
            if (CountLiving(true) >= 19) return;
            int index = Rival.Recruited;
            Role role = Elapsed > 100 && index % 7 == 6 ? Role.Siege :
                index % 5 == 4 ? Role.Brute : index % 3 == 1 ? Role.Skirmisher : Role.Raider;
            int cost = role == Role.Siege ? 44 : role == Role.Brute ? 32 : role == Role.Skirmisher ? 24 : 19;
            if (Rival.Supply < cost) return;
            PointF exit = FindSpawn(Rival.Barracks);
            if (exit.IsEmpty) return;
            Rival.Supply -= cost;
            Rival.Recruited++;
            Rival.NextTraining = Elapsed + (role == Role.Siege ? 8 : 5.5f);
            PostRival(AddUnit(role, exit), index % Field.Skirmish.Routes.Length);
        }

        Building ChooseRaidTarget(int flank)
        {
            Building target = Hall;
            float lowest = 182;
            foreach (Building b in Buildings)
            {
                if (b.Enemy || !b.Alive || !b.Ready || (b.Type != BuildingType.Warehouse && b.Type != BuildingType.Barracks && !IsProducer(b.Type))) continue;
                float score = Distance(Field.PassPoint(flank), b.Pos) * .28f + 52 * b.Hp / b.MaxHp;
                if (score >= lowest) continue;
                lowest = score;
                target = b;
            }
            return target;
        }

        void SettleSkirmish()
        {
            if (!Rival.Headquarters.Alive)
            {
                Phase = Phase.Won;
                Wave = StageWaves;
                Alert("敌军指挥所已攻破");
                EventSound = "complete";
            }
            else
            {
                int captured = (Rival.Warehouse.Alive ? 0 : 1) + (Rival.Barracks.Alive ? 0 : 1);
                Wave = captured;
            }
        }
    }
}
