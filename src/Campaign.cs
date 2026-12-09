using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Serialization;

namespace Qingxi
{
    enum Era { Ancient, Workshop, Industrial, Future }
    enum GearKind { Blade, Bow, Armor, Kit }

    [DataContract]
    sealed class Equipment
    {
        [DataMember] public PointF Pos;
        [DataMember] public GearKind Kind;
        [DataMember] public int Tier;
        public int Power { get { return Tier * 3; } }
        public string Name
        {
            get
            {
                string model = Kind == GearKind.Blade ? "战刃" : Kind == GearKind.Bow ? "强弓" : Kind == GearKind.Armor ? "护甲" : "医护包";
                return (Tier == 1 ? "精制" : Tier == 2 ? "合金" : "星核") + model;
            }
        }
        public string Detail
        {
            get
            {
                if (Kind == GearKind.Armor) return "战斗兵种、医护兵 · 生命 +" + Power * 3 + " · 减伤 " + Tier;
                if (Kind == GearKind.Kit) return "医护兵 · 治疗量 +" + Power;
                return (Kind == GearKind.Blade ? "刀盾兵、长矛兵 · 伤害 +" : "弓手、弩手 · 伤害 +") + Power + (Kind == GearKind.Bow ? " · 射程 +" + Power * 2 : "");
            }
        }
        public bool Fits(Unit unit)
        {
            switch (Kind)
            {
                case GearKind.Blade: return unit.Role == Role.Guard || unit.Role == Role.Pikeman;
                case GearKind.Bow: return unit.Role == Role.Archer || unit.Role == Role.Crossbowman;
                case GearKind.Kit: return unit.Role == Role.Medic;
                default: return Battle.IsSoldier(unit.Role) || unit.Role == Role.Medic || unit.Role == Role.Engineer;
            }
        }
    }

    [DataContract]
    sealed class ConstructionOrder
    {
        [DataMember] public BuildingType Type { get; private set; }
        [DataMember] public float Progress;
        public bool Ready { get { return Progress >= 1; } }
        public ConstructionOrder(BuildingType type) { Type = type; }
    }

    partial class Battle
    {
        public const int ConstructionLimit = 5, MaxLevel = 5;
        public readonly List<ConstructionOrder> Construction = new List<ConstructionOrder>();
        public readonly List<Equipment> GroundEquipment = new List<Equipment>();
        public Era Age { get; private set; }
        public int Chapter { get { return IsSkirmish ? 0 : StageIndex == 0 ? Math.Min(3, Cleared / 2) : Math.Min(1, Cleared / 2); } }
        public int Equipped { get; private set; }

        public static string EraName(Era era)
        {
            switch (era)
            {
                case Era.Workshop: return "工坊时代";
                case Era.Industrial: return "工业时代";
                case Era.Future: return "未来时代";
                default: return "古代";
            }
        }

        public static float ConstructionTime(BuildingType type)
        {
            if (type == BuildingType.Wall) return 3;
            if (type == BuildingType.Barracks || type == BuildingType.Pulse) return 8;
            return type == BuildingType.Clinic || type == BuildingType.Tower ? 6 : 5;
        }

        public static bool IsProducer(BuildingType type) { return type == BuildingType.Farm || type == BuildingType.Grove || type == BuildingType.Quarry; }
        public bool BuildingUnlocked(BuildingType type) { return type != BuildingType.Pulse || Age == Era.Future; }

        public bool QueueConstruction(BuildingType type)
        {
            if (PlayerEliminated) return false;
            if (type == BuildingType.Hall || !Hall.Alive || Phase == Phase.Won || Phase == Phase.Lost) return false;
            if (!BuildingUnlocked(type)) { Alert("脉冲塔需要未来时代"); return false; }
            if (Construction.Count >= ConstructionLimit) { Alert("建筑队列已满，先放置或取消一项"); return false; }
            int[] cost = Cost(type);
            if (!CanPay(cost)) { Alert("建造资源不足"); return false; }
            Pay(cost);
            Construction.Add(new ConstructionOrder(type));
            Alert(BuildingName(type) + "进入建筑队列");
            EventSound = "command";
            return true;
        }

        public bool CancelConstruction(int index)
        {
            if (index < 0 || index >= Construction.Count || Phase == Phase.Won || Phase == Phase.Lost) return false;
            BuildingType type = Construction[index].Type;
            int[] cost = Cost(type);
            for (int i = 0; i < cost.Length; i++) Bank[i] += cost[i];
            Construction.RemoveAt(index);
            Alert("已取消" + BuildingName(type) + "，资源已退回");
            return true;
        }

        void UpdateConstruction(float dt)
        {
            if (!Hall.Alive) return;
            ConstructionOrder next = Construction.Find(order => !order.Ready);
            if (next == null) return;
            float rate = Age >= Era.Industrial ? 1.25f : 1;
            next.Progress = Math.Min(1, next.Progress + dt * rate / ConstructionTime(next.Type));
            if (!next.Ready) return;
            Alert(BuildingName(next.Type) + "完工，点击建筑卡或队列项放置");
            Record(BuildingName(next.Type) + "完工待放置。");
            EventSound = "complete";
        }

        public Building PlacePrepared(ConstructionOrder order, PointF point, List<Unit> selected)
        {
            if (order == null || !order.Ready || !Construction.Contains(order) || !Hall.Alive || Phase == Phase.Won || Phase == Phase.Lost) return null;
            PointF p = Snap(point);
            string error = PlacementError(order.Type, p);
            if (error != null) { Alert(error); return null; }
            Building site = AddBuilding(order.Type, p, true);
            if (site.Type == BuildingType.Quarry) site.Ore = QuarrySource(p);
            Construction.Remove(order);
            RebuildNav();
            Built++;
            if (IsProducer(site.Type))
            {
                Unit worker = selected.Find(u => u.Active && u.Role == Role.Worker && u.Passenger == null) ??
                    NearestUnit(p, u => u.Active && u.Role == Role.Worker && u.Passenger == null && u.Job == Job.Idle);
                if (worker != null) Assign(worker, Job.Farm, site, p);
            }
            Record(BuildingName(site.Type) + "已部署。");
            EventSound = "command";
            return site;
        }

        Deposit QuarrySource(PointF point)
        {
            Deposit best = null;
            float range = 150 * 150;
            foreach (Deposit d in Deposits)
            {
                if (d.Type != Resource.Stone || d.Stock <= 0) continue;
                float distance = DistanceSquared(d.Pos, point);
                if (distance >= range) continue;
                range = distance;
                best = d;
            }
            return best;
        }

        public static int ExperienceForNext(Unit unit) { return 14 + (unit.Level - 1) * 11; }

        void AwardExperience(Unit unit, int points)
        {
            if (unit == null || unit.Enemy || unit.Role == Role.Worker || unit.Level >= MaxLevel) return;
            unit.Experience += points;
            while (unit.Level < MaxLevel && unit.Experience >= ExperienceForNext(unit))
            {
                unit.Experience -= ExperienceForNext(unit);
                unit.Level++;
                ApplyUpgrades(unit, true);
                AddEffect(unit.Pos, unit.Pos, 1.3f, EffectKind.Text, "升至 " + unit.Level + " 级");
                Record(RoleName(unit.Role) + "升至 " + unit.Level + " 级。");
            }
        }

        void ApplyUpgrades(Unit unit, bool levelOrEra)
        {
            if (unit.Enemy || unit.Role == Role.Worker) return;
            int previousMax = unit.MaxHp;
            int level = unit.Level - 1, era = (int)Age;
            unit.EquipmentEra = era;
            unit.MaxHp = unit.BaseHp + level * 9 + era * 9 + (unit.Armor == null ? 0 : unit.Armor.Power * 3);
            if (unit.Hp > 0) unit.Hp = Math.Min(unit.MaxHp, unit.Hp + (levelOrEra ? Math.Max(0, unit.MaxHp - previousMax) : 0));
            if (!IsSoldier(unit.Role)) return;
            unit.Damage = (HasTech(Tech.Ironwork) ? ImprovedDamage(unit.BaseDamage) : unit.BaseDamage) + level * 3 + era * 4 + (unit.Weapon == null ? 0 : unit.Weapon.Power);
            unit.Reach = unit.BaseReach + (unit.Ranged ? era * 12 + (unit.Weapon == null ? 0 : unit.Weapon.Power * 2) : 0);
        }

        void DropEquipment(Unit enemy)
        {
            if (Defeated % 4 != 1 && enemy.Role != Role.Siege) return;
            GearKind kind = enemy.Role == Role.Siege || enemy.Role == Role.Brute ? GearKind.Armor : (GearKind)(((Defeated - 1) / 4) % 4);
            PointF pos = WalkableGoal(enemy.Pos);
            int strength = Wave + StageIndex * 2;
            int tier = strength >= 7 ? 3 : strength >= 4 ? 2 : 1;
            GroundEquipment.Add(new Equipment { Kind = kind, Pos = pos, Tier = tier });
            AddEffect(pos, pos, 1f, EffectKind.Text, "装备掉落");
        }

        void OrderPickup(List<Unit> units, Equipment item)
        {
            Unit carrier = null;
            float best = float.MaxValue;
            foreach (Unit u in units)
            {
                if (!item.Fits(u)) continue;
                float distance = DistanceSquared(u.Pos, item.Pos);
                if (distance >= best) continue;
                best = distance;
                carrier = u;
            }
            if (carrier == null) { Alert(item.Detail); return; }
            Assign(carrier, Job.Pickup, item, item.Pos);
            Alert(RoleName(carrier.Role) + "前去拾取" + item.Name);
        }

        void PickUp(Unit unit, float dt)
        {
            var item = unit.Target as Equipment;
            if (item == null || !GroundEquipment.Contains(item)) { Idle(unit); return; }
            if (!Approach(unit, item.Pos, 15, dt)) return;
            Equip(unit, item);
            Idle(unit);
        }

        bool LootAutomatically(Unit unit, float dt, bool roam)
        {
            if (GroundEquipment.Count == 0) { unit.LootTarget = null; return false; }
            const float pickupRange = 19, searchRange = 96;
            Equipment item = unit.LootTarget;
            if (item != null && (!roam || !GroundEquipment.Contains(item) || !CanAutoEquip(unit, item))) unit.LootTarget = item = null;
            if (item == null && Elapsed >= unit.NextLootCheck)
            {
                unit.NextLootCheck = Elapsed + .34f + unit.Id % 6 * .035f;
                float best = roam ? searchRange * searchRange : pickupRange * pickupRange;
                foreach (Equipment candidate in GroundEquipment)
                {
                    float distance = DistanceSquared(unit.Pos, candidate.Pos);
                    if (distance > best || (roam && DistanceSquared(unit.Anchor, candidate.Pos) > searchRange * searchRange) ||
                        !CanAutoEquip(unit, candidate) || !ClearSegment(unit.Pos, candidate.Pos)) continue;
                    best = distance;
                    item = candidate;
                }
            }
            if (item == null) return false;
            if (DistanceSquared(unit.Pos, item.Pos) <= pickupRange * pickupRange)
            {
                Equip(unit, item);
                unit.LootTarget = null;
                return false;
            }
            if (!roam) return false;
            unit.LootTarget = item;
            Approach(unit, item.Pos, pickupRange - 2, dt);
            return unit.Moving;
        }

        bool CanAutoEquip(Unit unit, Equipment item)
        {
            Equipment current = item.Kind == GearKind.Armor ? unit.Armor : unit.Weapon;
            return item.Fits(unit) && (current == null || item.Tier > current.Tier) &&
                !Units.Exists(other => other != unit && other.Active &&
                    (other.LootTarget == item || (other.Job == Job.Pickup && other.Target == item)));
        }

        void Equip(Unit unit, Equipment item)
        {
            Equipment previous = item.Kind == GearKind.Armor ? unit.Armor : unit.Weapon;
            GroundEquipment.Remove(item);
            if (item.Kind == GearKind.Armor) unit.Armor = item;
            else unit.Weapon = item;
            if (previous != null)
            {
                previous.Pos = item.Pos;
                GroundEquipment.Add(previous);
            }
            Equipped++;
            ApplyUpgrades(unit, false);
            Record(RoleName(unit.Role) + "装备了" + item.Name + "。");
            AddEffect(unit.Pos, unit.Pos, 1.15f, EffectKind.Text, item.Name);
            EventSound = "complete";
        }
    }
}
