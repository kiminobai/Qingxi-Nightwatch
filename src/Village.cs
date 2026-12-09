using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Serialization;

namespace Qingxi
{
    enum CropStage { Empty, Growing, Ripe }
    enum Tech { Cultivation, Ironwork, Medicine, Workshop, Industry, Future }

    [DataContract]
    sealed class TrainingOrder
    {
        [DataMember] public Role Role { get; private set; }
        [DataMember] public float Elapsed;

        public TrainingOrder(Role role) { Role = role; }
        public float Progress { get { return Math.Min(1, Elapsed / Battle.TrainingTime(Role)); } }
    }

    partial class Battle
    {
        public const int TrainingLimit = 5;
        readonly bool[] technologies = new bool[6];
        public Tech? Researching { get; private set; }
        public float ResearchProgress { get; private set; }
        public int FarmFood { get; private set; }

        public int ReservedPopulation
        {
            get
            {
                int count = 0;
                foreach (Building building in Buildings) count += building.Training.Count;
                return count;
            }
        }

        public bool HasTech(Tech tech) { return technologies[(int)tech]; }

        public static string TechName(Tech tech)
        {
            if (tech == Tech.Cultivation) return "精耕";
            if (tech == Tech.Ironwork) return "铁器";
            if (tech >= Tech.Workshop) return EraName(EraFor(tech));
            return "医术";
        }

        public static Era EraFor(Tech tech) { return (Era)((int)tech - (int)Tech.Workshop + 1); }
        public Tech? NextEraTech { get { return Age == Era.Future ? (Tech?)null : (Tech)((int)Tech.Workshop + (int)Age); } }

        public static int[] Cost(Tech tech)
        {
            if (tech == Tech.Cultivation) return new[] { 40, 15, 0 };
            if (tech == Tech.Ironwork) return new[] { 55, 25, 18 };
            if (tech == Tech.Workshop) return new[] { 65, 30, 32 };
            if (tech == Tech.Industry) return new[] { 95, 52, 45 };
            if (tech == Tech.Future) return new[] { 125, 75, 62 };
            return new[] { 30, 20, 24 };
        }

        public static float ResearchTime(Tech tech)
        {
            if (tech == Tech.Industry) return 18;
            if (tech == Tech.Future) return 22;
            return tech == Tech.Cultivation ? 12 : tech == Tech.Ironwork ? 16 : 14;
        }

        public bool StartResearch(Tech tech)
        {
            if (!Hall.Alive || !Hall.Ready || Phase == Phase.Won || Phase == Phase.Lost) return false;
            if (HasTech(tech)) { Alert(TechName(tech) + "已研究完成"); return false; }
            if (tech >= Tech.Workshop && NextEraTech != tech) { Alert("时代必须按顺序推进"); return false; }
            if (Researching.HasValue) { Alert("议事堂正在研究" + TechName(Researching.Value)); return false; }
            int[] cost = Cost(tech);
            if (!CanPay(cost)) { Alert("研究资源不足"); return false; }

            Pay(cost);
            Researching = tech;
            ResearchProgress = 0;
            Record("议事堂开始研究" + TechName(tech) + "。");
            Alert("正在研究" + TechName(tech));
            EventSound = "command";
            return true;
        }

        void UpdateResearch(float dt)
        {
            if (!Researching.HasValue || !Hall.Alive) return;
            Tech tech = Researching.Value;
            ResearchProgress = Math.Min(1, ResearchProgress + dt / ResearchTime(tech));
            if (ResearchProgress < 1) return;

            technologies[(int)tech] = true;
            Researching = null;
            if (tech >= Tech.Workshop) Age = EraFor(tech);
            if (tech == Tech.Ironwork || tech >= Tech.Workshop)
                foreach (Unit unit in Units)
                    if (!unit.Enemy && !unit.Dead) ApplyUpgrades(unit, tech >= Tech.Workshop);
            Record(TechName(tech) + "研究完成。");
            Alert(TechName(tech) + "研究完成，效果已生效");
            EventSound = "complete";
        }

        static bool IsSoldier(Role role) { return role == Role.Guard || role == Role.Archer; }
        static int ImprovedDamage(int baseDamage) { return baseDamage * 5 / 4; }

        public static BuildingType RecruitAt(Role role)
        {
            return role == Role.Worker ? BuildingType.Hall : role == Role.Medic ? BuildingType.Clinic : BuildingType.Barracks;
        }

        public static float TrainingTime(Role role) { return role == Role.Guard ? 5f : 6f; }

        public Building DefaultBarracks()
        {
            return Buildings.Find(b => b.Type == BuildingType.Barracks && b.Alive && b.Ready);
        }

        public int QueueTraining(Building barracks, Role role, int amount)
        {
            if (!IsSoldier(role) || amount <= 0 || Phase == Phase.Won || Phase == Phase.Lost) return 0;
            if (barracks == null || barracks.Type != BuildingType.Barracks || !barracks.Alive || !barracks.Ready)
            {
                Alert("需要一座已完工的兵营");
                return 0;
            }
            int free = TrainingLimit - barracks.Training.Count;
            if (free == 0) { Alert("这座兵营的训练队列已满"); return 0; }
            int population = UnitCap - Population - ReservedPopulation;
            if (population <= 0) { Alert("村庄人口已满，训练队列也占人口"); return 0; }

            int[] cost = Cost(role);
            int limit = Math.Min(amount, Math.Min(free, population));
            int queued = 0;
            for (; queued < limit && CanPay(cost); queued++)
            {
                Pay(cost);
                barracks.Training.Add(new TrainingOrder(role));
            }
            if (queued == 0) Alert("训练资源不足");
            else
            {
                Alert(queued + " 名" + RoleName(role) + "已加入训练队列");
                EventSound = "command";
            }
            return queued;
        }

        public bool CancelTraining(Building barracks, int index)
        {
            if (barracks == null || !barracks.Alive || index < 0 || index >= barracks.Training.Count || Phase == Phase.Won || Phase == Phase.Lost) return false;
            Role role = barracks.Training[index].Role;
            RefundTraining(role);
            barracks.Training.RemoveAt(index);
            if (index == 0) ResetExitCheck(barracks);
            Alert("已取消训练" + RoleName(role) + "，资源已退回");
            EventSound = "command";
            return true;
        }

        void UpdateTraining(Building barracks, float dt)
        {
            if (!barracks.Alive)
            {
                foreach (TrainingOrder item in barracks.Training) RefundTraining(item.Role);
                barracks.Training.Clear();
                ResetExitCheck(barracks);
                Record("兵营被毁，未完成训练的资源已退回。");
                return;
            }

            TrainingOrder order = barracks.Training[0];
            float length = TrainingTime(order.Role);
            order.Elapsed = Math.Min(length, order.Elapsed + dt * (Age >= Era.Industrial ? 1.25f : 1));
            if (order.Elapsed < length || Elapsed < barracks.NextExitCheck) return;

            PointF exit = FindSpawn(barracks);
            if (exit.IsEmpty)
            {
                barracks.ExitBlocked = true;
                barracks.NextExitCheck = Elapsed + .24f;
                return;
            }

            barracks.Training.RemoveAt(0);
            ResetExitCheck(barracks);
            FinishRecruitment(order.Role, barracks, exit);
        }

        void RefundTraining(Role role)
        {
            int[] cost = Cost(role);
            for (int i = 0; i < cost.Length; i++) Bank[i] += cost[i];
        }

        static void ResetExitCheck(Building barracks)
        {
            barracks.ExitBlocked = false;
            barracks.NextExitCheck = 0;
        }

        public bool SetRally(Building barracks, PointF? location)
        {
            if (barracks == null || barracks.Type != BuildingType.Barracks || !barracks.Alive || !barracks.Ready)
            {
                Alert("请先完成兵营建造");
                return false;
            }
            barracks.Rally = location.HasValue ? (PointF?)WalkableGoal(location.Value) : null;
            Alert(barracks.Rally.HasValue ? "兵营集结点已设定，新兵会自动前往" : "兵营集结点已取消");
            if (barracks.Rally.HasValue) AddEffect(barracks.Rally.Value, barracks.Rally.Value, .63f, EffectKind.MoveOrder);
            EventSound = "command";
            return true;
        }

        void TendField(Unit worker, float dt)
        {
            var field = worker.Target as Building;
            if (worker.Cargo > 0)
            {
                DepositCargo(worker, dt);
                return;
            }
            if (field == null || !field.Alive) { Idle(worker); return; }
            if (field.Type == BuildingType.Quarry && (field.Ore == null || field.Ore.Stock == 0)) { Idle(worker); return; }
            if (!Approach(worker, field.Pos, field.Radius + 17, dt)) return;

            if (field.Type == BuildingType.Quarry)
            {
                if ((worker.Work += dt) < 1.2f) return;
                worker.Work = 0;
                worker.Cargo = Math.Min(20 + (int)Age * 2, field.Ore.Stock);
                worker.CargoType = Resource.Stone;
                field.Ore.Stock -= worker.Cargo;
                return;
            }

            if (field.Crop == CropStage.Empty)
            {
                field.CropProgress += dt / 1.4f;
                worker.Work = 0;
                if (field.CropProgress < 1) return;
                field.Crop = CropStage.Growing;
                field.CropProgress = 0;
                return;
            }
            if (field.Crop != CropStage.Ripe || (worker.Work += dt) < 1.15f) return;

            worker.Work = 0;
            worker.Cargo = Math.Min(15, field.HarvestRemaining);
            worker.CargoType = field.Type == BuildingType.Grove ? Resource.Wood : Resource.Food;
            worker.FromFarm = field.Type == BuildingType.Farm;
            field.HarvestRemaining -= worker.Cargo;
            if (field.HarvestRemaining == 0)
            {
                field.Crop = CropStage.Empty;
                field.CropProgress = 0;
            }
        }

        void GrowCrops(Building field, float dt)
        {
            if (field.Crop != CropStage.Growing) return;
            bool improved = HasTech(Tech.Cultivation);
            field.CropProgress = Math.Min(1, field.CropProgress + dt / (improved ? 6f : 8f));
            if (field.CropProgress < 1) return;
            field.Crop = CropStage.Ripe;
            field.HarvestRemaining = (improved ? 42 : 28) + (int)Age * 4;
        }

        static Unit ChooseRescuer(List<Unit> units, PointF point)
        {
            Unit best = null;
            int priority = 3;
            float distance = float.MaxValue;
            foreach (Unit unit in units)
            {
                int rank = unit.Role == Role.Medic ? 0 : unit.Role == Role.Worker ? 1 : 2;
                float range = DistanceSquared(unit.Pos, point);
                if (rank > priority || (rank == priority && range >= distance)) continue;
                best = unit;
                priority = rank;
                distance = range;
            }
            return best;
        }

        const float FieldHealRange = 69, MedicSearchRange = 128;

        void Triage(Unit medic, float dt)
        {
            if (Elapsed >= medic.SeekAt)
            {
                medic.SeekAt = Elapsed + .28f;
                medic.Engaged = FindPatientInRange(medic) ?? NearestUnit(medic.Pos, u => IsWoundedAlly(medic, u) &&
                    DistanceSquared(medic.Pos, u.Pos) <= MedicSearchRange * MedicSearchRange &&
                    DistanceSquared(medic.Anchor, u.Pos) <= MedicSearchRange * MedicSearchRange);
                if (medic.Engaged == null)
                {
                    Unit casualty = NearestUnit(medic.Pos, u => DistanceSquared(medic.Pos, u.Pos) <= 116 * 116 && CanRescue(u));
                    if (casualty != null && ClinicNear(casualty.Pos) != null)
                    {
                        Assign(medic, Job.Rescue, casualty, casualty.Pos);
                        return;
                    }
                }
            }

            Unit patient = medic.Engaged;
            if (CanHeal(medic, patient)) ApplyFieldHeal(medic, patient);
            else if (IsWoundedAlly(medic, patient) && DistanceSquared(medic.Anchor, patient.Pos) <= MedicSearchRange * MedicSearchRange)
                Approach(medic, patient.Pos, FieldHealRange - 6, dt);
            else if (DistanceSquared(medic.Pos, medic.Anchor) > 9 * 9)
                Approach(medic, medic.Anchor, 7, dt);
        }

        bool CanRescue(Unit unit)
        {
            return unit != null && !unit.Enemy && unit.Down && !unit.Dead && unit.Carrier == null && unit.InClinic == null &&
                !Units.Exists(helper => helper.Active && helper.Job == Job.Rescue && helper.Target == unit);
        }

        void Escort(Unit medic, float dt)
        {
            Unit ally = medic.Target as Unit;
            if (ally == null || !ally.Active)
            {
                if (ally != null && CanRescue(ally) && ClinicNear(ally.Pos) != null) Assign(medic, Job.Rescue, ally, ally.Pos);
                else Idle(medic);
                return;
            }
            medic.TargetPoint = ally.Pos;
            Approach(medic, ally.Pos, 40, dt);
            Aid(medic, ally);
        }

        void SupportSquad(Unit medic, float dt)
        {
            if (medic.SupportSquad == null) { Idle(medic); return; }
            Unit teammate = medic.Engaged;
            if (Elapsed >= medic.SeekAt || (teammate != null && !CanFollowInSquad(teammate)))
            {
                medic.SeekAt = Elapsed + .25f + medic.Id % 4 * .02f;
                Unit casualty = FindSquadCasualty(medic);
                if (casualty != null && ClinicNear(casualty.Pos) != null)
                {
                    Assign(medic, Job.Rescue, casualty, medic.TargetPoint, keepSupport: true);
                    Record("医护兵前往救援倒地队友。");
                    return;
                }
                medic.Engaged = teammate = FindSupportTeammate(medic);
            }
            if (teammate == null)
            {
                if (Array.Exists(medic.SupportSquad, u => u != null && u != medic && !u.Dead && (u.Role != Role.Medic || !u.Active)))
                {
                    if (medic.SupportMoveOrder) Approach(medic, medic.TargetPoint, 8, dt);
                    Aid(medic, null);
                }
                else Idle(medic);
                return;
            }

            PointF forward = PointF.Empty;
            if (teammate.Job == Job.Move || teammate.Job == Job.Attack || teammate.Job == Job.AttackMove)
                forward = Plus(teammate.TargetPoint, -teammate.Pos.X, -teammate.Pos.Y);
            if (!medic.SupportMoveOrder)
            {
                Unit threat = teammate.Target as Unit;
                if (threat == null || !threat.Active) threat = teammate.Engaged;
                if (threat != null && threat.Enemy && threat.Active)
                    forward = Plus(threat.Pos, -teammate.Pos.X, -teammate.Pos.Y);
            }
            if (DistanceSquared(forward, PointF.Empty) < 18 * 18)
                forward = Plus(medic.TargetPoint, -medic.Anchor.X, -medic.Anchor.Y);
            float length = Distance(forward, PointF.Empty);
            if (length < 1) { forward = new PointF(teammate.Facing, 0); length = 1; }

            const float rearDistance = 42;
            PointF rear = Plus(teammate.Pos, -forward.X * rearDistance / length, -forward.Y * rearDistance / length);
            Approach(medic, new PointF(Limit(rear.X, Width), Limit(rear.Y, Height)), 8, dt);
            Aid(medic, null);
        }

        Unit FindSupportTeammate(Unit medic)
        {
            Unit lead = null, wounded = null;
            float leadDistance = float.MaxValue, woundedDistance = MedicSearchRange * MedicSearchRange;
            foreach (Unit teammate in medic.SupportSquad)
            {
                if (!CanFollowInSquad(teammate) || teammate.Role == Role.Medic) continue;
                float distance = DistanceSquared(medic.Pos, teammate.Pos);
                if (distance < woundedDistance && IsWoundedAlly(medic, teammate))
                {
                    wounded = teammate;
                    woundedDistance = distance;
                }
                // Stay close to the front line when no nearby squadmate needs attention.
                if (lead == null || (lead.Ranged && !teammate.Ranged) || (lead.Ranged == teammate.Ranged && distance < leadDistance))
                {
                    lead = teammate;
                    leadDistance = distance;
                }
            }
            return wounded ?? lead;
        }

        Unit FindSquadCasualty(Unit medic)
        {
            Unit casualty = null;
            float closest = float.MaxValue;
            foreach (Unit teammate in medic.SupportSquad)
            {
                if (!CanRescue(teammate)) continue;
                float distance = DistanceSquared(medic.Pos, teammate.Pos);
                if (distance >= closest) continue;
                closest = distance;
                casualty = teammate;
            }
            return casualty;
        }

        static bool CanFollowInSquad(Unit unit)
        {
            return unit != null && unit.Active && unit.Passenger == null &&
                unit.Job != Job.Rescue && unit.Job != Job.Treat && unit.Job != Job.Carry &&
                (unit.Job != Job.Return || unit.ReturnSquad == null);
        }

        void Aid(Unit medic, Unit preferred)
        {
            if (medic.Cooldown > 0) return;
            Unit patient = CanHeal(medic, preferred) ? preferred : null;
            if (patient == null && medic.SupportSquad != null) patient = FindPatientInRange(medic, medic.SupportSquad);
            if (patient == null) patient = FindPatientInRange(medic);
            if (patient == null) { medic.Cooldown = .19f; return; }
            ApplyFieldHeal(medic, patient);
        }

        Unit FindPatientInRange(Unit medic, IList<Unit> candidates = null)
        {
            candidates = candidates ?? Units;
            Unit patient = null;
            float lowestHealth = 1, nearest = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                Unit ally = candidates[i];
                if (!IsWoundedAlly(medic, ally)) continue;
                float distance = DistanceSquared(medic.Pos, ally.Pos);
                if (distance > FieldHealRange * FieldHealRange) continue;
                float health = ally.Hp / (float)ally.MaxHp;
                if (health > lowestHealth || (health == lowestHealth && distance >= nearest)) continue;
                patient = ally;
                lowestHealth = health;
                nearest = distance;
            }
            return patient;
        }

        void ApplyFieldHeal(Unit medic, Unit patient)
        {
            if (medic.Cooldown > 0) return;
            medic.Cooldown = 1.08f;
            int amount = (HasTech(Tech.Medicine) ? 18 : 12) + (medic.Level - 1) * 2 + (int)Age * 2 + (medic.Weapon == null ? 0 : medic.Weapon.Power);
            int restored = Math.Min(amount, patient.MaxHp - patient.Hp);
            patient.Hp += restored;
            AwardExperience(medic, 2);
            AddEffect(Plus(medic.Pos, 0, -11), Plus(patient.Pos, 0, -14), .82f, EffectKind.Heal, "+" + restored);
        }

        static bool CanHeal(Unit medic, Unit ally)
        {
            return IsWoundedAlly(medic, ally) && DistanceSquared(medic.Pos, ally.Pos) <= FieldHealRange * FieldHealRange;
        }

        static bool IsWoundedAlly(Unit medic, Unit ally)
        {
            return ally != null && ally != medic && !ally.Enemy && ally.Active && ally.Hp < ally.MaxHp;
        }
    }
}
