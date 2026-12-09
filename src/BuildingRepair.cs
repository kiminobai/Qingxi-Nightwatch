using System;
using System.Collections.Generic;
using System.Drawing;

namespace Qingxi
{
    partial class Battle
    {
        const float RepairSearchRange = 230, RepairSquadLeash = 112, RepairTravelLimit = 8;

        public bool CanRepairBuilding(Building site)
        {
            return site != null && site.Alive && site.Ready && site.Hp < site.MaxHp && !AreHostile(0, site.Side);
        }

        bool OrderRepair(List<Unit> selection, Building site)
        {
            if (!CanRepairBuilding(site)) return false;

            int ordered = 0;
            foreach (Unit engineer in selection)
            {
                if (engineer.Role != Role.Engineer) continue;
                Assign(engineer, Job.Repair, site, site.Pos);
                ordered++;
            }
            if (ordered == 0) return false;

            Alert(ordered + " 名修理工前往修理" + BuildingName(site.Type));
            AddEffect(site.Pos, site.Pos, .6f, EffectKind.MoveOrder);
            EventSound = "command";
            return true;
        }

        void SeekRepair(Unit engineer)
        {
            if (!HasTech(Tech.Engineering) || Elapsed < engineer.SeekAt) return;
            engineer.SeekAt = Elapsed + .48f + engineer.Id % 5 * .04f;
            TryNearbyRepair(engineer, null);
        }

        bool TryNearbyRepair(Unit engineer, Unit lead)
        {
            if (lead != null && DistanceSquared(engineer.Pos, lead.Pos) > RepairSquadLeash * RepairSquadLeash) return false;
            Building nearest = null;
            float closest = RepairSearchRange * RepairSearchRange;
            foreach (Building site in Buildings)
            {
                if (!CanRepairBuilding(site)) continue;
                float distance = DistanceSquared(engineer.Pos, site.Pos);
                if (distance >= closest || (lead != null && DistanceSquared(lead.Pos, site.Pos) > RepairSearchRange * RepairSearchRange)) continue;
                closest = distance;
                nearest = site;
            }
            if (nearest == null) return false;

            bool following = lead != null;
            Assign(engineer, Job.Repair, nearest, following ? engineer.TargetPoint : nearest.Pos, keepSupport: following);
            return true;
        }

        void SupportEngineer(Unit engineer, float dt)
        {
            if (engineer.SupportSquad == null) { Idle(engineer); return; }

            Unit lead = engineer.Engaged;
            if (Elapsed >= engineer.SeekAt || (lead != null && !CanLeadEngineer(lead)))
            {
                engineer.SeekAt = Elapsed + .34f + engineer.Id % 5 * .035f;
                engineer.Engaged = lead = FindEngineerLead(engineer);
                if (lead != null && engineer.Job == Job.SquadSupport && HasTech(Tech.Engineering) &&
                    TryNearbyRepair(engineer, lead)) return;
            }
            if (lead == null)
            {
                if (Approach(engineer, engineer.TargetPoint, 8, dt) &&
                    !Array.Exists(engineer.SupportSquad, u => u != null && u.Role != Role.Engineer && !u.Dead))
                    Idle(engineer);
                return;
            }
            if (FollowSquadRear(engineer, lead, dt) && engineer.Job == Job.Return)
            {
                Assign(engineer, Job.SquadSupport, null, engineer.TargetPoint, keepSupport: true);
                engineer.Engaged = lead;
                engineer.SeekAt = Elapsed + .5f;
            }
        }

        static bool CanLeadEngineer(Unit unit)
        {
            return CanFollowInSquad(unit) && unit.Role != Role.Engineer &&
                (unit.Role != Role.Medic || unit.SupportSquad == null);
        }

        static Unit FindEngineerLead(Unit engineer)
        {
            Unit lead = null;
            float distance = float.MaxValue;
            foreach (Unit teammate in engineer.SupportSquad)
            {
                if (!CanLeadEngineer(teammate)) continue;
                float range = DistanceSquared(engineer.Pos, teammate.Pos);
                if (range >= distance) continue;
                lead = teammate;
                distance = range;
            }
            return lead;
        }

        static void FinishRepair(Unit engineer)
        {
            if (engineer.SupportSquad != null)
                Assign(engineer, Job.Return, null, engineer.TargetPoint, keepSupport: true);
            else Idle(engineer);
        }

        void RepairBuilding(Unit engineer, float dt)
        {
            var site = engineer.Target as Building;
            if (!CanRepairBuilding(site))
            {
                FinishRepair(engineer);
                return;
            }
            if (!Approach(engineer, site.Pos, site.Radius + 16, dt))
            {
                if (engineer.SupportSquad != null && (engineer.Work += dt) >= RepairTravelLimit) FinishRepair(engineer);
                return;
            }
            engineer.Work = 0;
            if (engineer.Cooldown > 0) return;

            engineer.Cooldown = .95f;
            engineer.Facing = site.Pos.X >= engineer.Pos.X ? 1 : -1;
            engineer.Swing = .25f;
            int amount = Math.Min(site.MaxHp - site.Hp,
                (HasTech(Tech.Engineering) ? 26 : 16) + (engineer.Level - 1) * 2 + (int)Age * 2);
            site.Hp += amount;
            AwardExperience(engineer, 2);
            PointF mark = Plus(site.Pos, 0, -Art.BuildingHeight(site.Type) + 12);
            AddEffect(mark, mark, .7f, EffectKind.Repair, "+" + amount);
            if (site.Hp == site.MaxHp) FinishRepair(engineer);
        }
    }
}
