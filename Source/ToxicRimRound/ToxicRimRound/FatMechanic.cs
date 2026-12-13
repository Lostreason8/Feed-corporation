using System;
using System.Collections.Generic;
using System.Reflection;
using RimRound.Comps;
using RimWorld;
using Verse;
using Verse.AI;

namespace ToxicRimRound
{
    // ---------- Общие функции ----------
    public static class FC_FatUtil
    {
        public const float TargetWeightKg = 70f;   // ниже этого веса не откачиваем
        public const float TankCapacity = 200f;    // литров в баке (1 кг = 1 л)
        public const int ExtractDurationTicks = 2500;   // откачка растягивается на ~1 час
        public const int InjectDurationTicks = 7500;
        public const int Chunks = 10;                   // на сколько частей делим    // вливание растягивается на ~3 часа

        static MethodInfo kilosMethod;
        static bool kilosSearched;

        // Вес пешки в кг (через метод RimRound, найденный рефлексией). -1 = у пешки нет веса RimRound.
        public static float GetWeightKg(Pawn pawn)
        {
            try
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RimRound_Weight");
                if (def == null || pawn == null || pawn.health == null) return -1f;
                Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(def);
                if (h == null) return -1f;

                if (!kilosSearched)
                {
                    kilosSearched = true;
                    Type t = GenTypes.GetTypeInAnyAssembly("RimRound.Utilities.HediffUtility");
                    if (t != null)
                    {
                        foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                        {
                            if (m.Name != "SeverityToKilosWithBaseWeight") continue;
                            ParameterInfo[] ps = m.GetParameters();
                            if (ps.Length == 1 && ps[0].ParameterType == typeof(float)) { kilosMethod = m; break; }
                        }
                    }
                    if (kilosMethod == null)
                        Log.Error("[Feed corporation] Method not found RimRound SeverityToKilosWithBaseWeight(float).");
                }
                if (kilosMethod == null) return -1f;
                return Convert.ToSingle(kilosMethod.Invoke(null, new object[] { h.Severity }));
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Weight reading error: " + e);
                return -1f;
            }
        }

        // Ставит в очередь RimRound потерю веса. Возвращает сколько кг будет откачано.
        public static float QueueExtraction(Pawn pawn, float freeLiters, bool instant = false)
        {
            float weight = GetWeightKg(pawn);
            if (weight < 0f) return 0f;
            float kg = Math.Min(weight - TargetWeightKg, freeLiters);
            if (kg <= 0.01f) return 0f;
            FullnessAndDietStats_ThingComp comp = pawn.GetComp<FullnessAndDietStats_ThingComp>();
            if (comp == null) return 0f;
            // duration = 0 -> изменение постоянное. Растягиваем на части, сдвигая время применения.
            int now = Find.TickManager.TicksGame;
            // RimRound берёт из очереди по 1 запросу за раз, поэтому для мгновенного эффекта нужен ОДИН запрос.
            int parts = instant ? 1 : Chunks;
            for (int i = 0; i < parts; i++)
                comp.activeWeightLossRequests.Enqueue(
                    new WeightGainRequest(-kg / parts, now + (instant ? 0 : i * (ExtractDurationTicks / Chunks)), 0, false, false));
            return kg;
        }

        // Ставит в очередь RimRound набор веса.
        public static bool QueueInjection(Pawn pawn, float kg, bool instant = true)
        {
            FullnessAndDietStats_ThingComp comp = pawn.GetComp<FullnessAndDietStats_ThingComp>();
            if (comp == null) return false;
            // ВАЖНО: duration должен быть 0, иначе RimRound потом сам отнимет вес обратно!
            int now = Find.TickManager.TicksGame;
            int parts = instant ? 1 : Chunks;
            for (int i = 0; i < parts; i++)
                comp.activeWeightGainRequests.Enqueue(
                    new WeightGainRequest(kg / parts, now + (instant ? 0 : i * (InjectDurationTicks / Chunks)), 0, i == 0, false));
            return true;
        }

        public static void PlaceNear(Thing thing, Map map, IntVec3 pos)
        {
            if (map == null) { thing.Destroy(); return; }
            GenPlace.TryPlaceThing(thing, pos, map, ThingPlaceMode.Near);
        }

        public static void SpawnInjector(Map map, IntVec3 pos)
        {
            PlaceNear(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("FC_FatInjector")), map, pos);
        }

        public static void SpawnExtractor(float liters, Map map, IntVec3 pos)
        {
            ThingWithComps ext = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("FC_FatExtractor"));
            Comp_FatExtractor tank = ext.GetComp<Comp_FatExtractor>();
            if (tank != null) tank.Liters = liters;
            PlaceNear(ext, map, pos);
        }
    }

    // ---------- Бак откачивателя (хранит литры) ----------
    public class CompProperties_FatExtractor : CompProperties
    {
        public float capacity = 200f;
        public CompProperties_FatExtractor() { compClass = typeof(Comp_FatExtractor); }
    }

    public class Comp_FatExtractor : ThingComp
    {
        public float Liters;
        CompProperties_FatExtractor Props { get { return (CompProperties_FatExtractor)props; } }
        public float Capacity { get { return Props.capacity; } }
        public float FreeLiters { get { return Capacity - Liters; } }
        public bool IsFull { get { return Liters >= Capacity - 0.01f; } }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref Liters, "fcFatLiters", 0f);
        }

        public override string CompInspectStringExtra()
        {
            return "Fat in tank: " + Liters.ToString("F1") + " / " + Capacity.ToString("F0") + " L";
        }
    }

    // ---------- Самостоятельное использование откачивателя (ПКМ по предмету) ----------
    public class CompUseEffect_FatExtract : CompUseEffect
    {
        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            Comp_FatExtractor tank = parent.GetComp<Comp_FatExtractor>();
            if (tank == null) return;

            float kg = FC_FatUtil.QueueExtraction(usedBy, tank.FreeLiters, true);
            if (kg <= 0f)
            {
                Messages.Message(usedBy.LabelShort + ": nothing to extract (weight is already " + FC_FatUtil.TargetWeightKg + " kg or less, or no RimRound weight).",
                    usedBy, MessageTypeDefOf.RejectInput, false);
                return;
            }
            tank.Liters += kg;
            Messages.Message(usedBy.LabelShort + " extracts " + kg.ToString("F1") + " L of fat.",
                usedBy, MessageTypeDefOf.PositiveEvent, false);

            if (tank.IsFull)
            {
                Map map = parent.MapHeld ?? usedBy.MapHeld;
                IntVec3 pos = parent.Spawned ? parent.Position : usedBy.PositionHeld;
                FC_FatUtil.SpawnInjector(map, pos);
                parent.Destroy();
                Messages.Message("The fat extractor is full and has become a fat injector.", usedBy, MessageTypeDefOf.PositiveEvent, false);
            }
        }
    }

    // ---------- Ручной слив вливателя: получаем 200 предметов жира ----------
    public class CompUseEffect_FatDrain : CompUseEffect
    {
        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            Map map = parent.MapHeld ?? usedBy.MapHeld;
            IntVec3 pos = parent.Spawned ? parent.Position : usedBy.PositionHeld;
            if (map == null) return;

            Thing fat = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("FC_Fat"));
            fat.stackCount = 200;
            parent.Destroy();
            GenPlace.TryPlaceThing(fat, pos, map, ThingPlaceMode.Near);
            Messages.Message("200 kg of fat drained from the injector.", usedBy, MessageTypeDefOf.NeutralEvent, false);
        }
    }

    // ---------- Операция: откачка жира пациента в откачиватель ----------
    public class Recipe_FatExtract : Recipe_Surgery
    {
        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            float liters = 0f;
            foreach (Thing t in ingredients)
            {
                ThingWithComps twc = t as ThingWithComps;
                Comp_FatExtractor c = twc != null ? twc.GetComp<Comp_FatExtractor>() : null;
                if (c != null) { liters = c.Liters; break; }
            }

            float kg = FC_FatUtil.QueueExtraction(pawn, FC_FatUtil.TankCapacity - liters, true);
            liters += kg;

            // Старый откачиватель уничтожится сам (это ингредиент), поэтому кладём новый.
            Pawn spot = billDoer ?? pawn;
            Map map = spot.MapHeld;
            IntVec3 pos = spot.PositionHeld;
            if (liters >= FC_FatUtil.TankCapacity - 0.01f) FC_FatUtil.SpawnInjector(map, pos);
            else FC_FatUtil.SpawnExtractor(liters, map, pos);

            Messages.Message(kg > 0f
                ? "Extracted " + kg.ToString("F1") + " L of fat from " + pawn.LabelShort + ". [build 5]"
                : "Nothing to extract from " + pawn.LabelShort + ".",
                pawn, MessageTypeDefOf.NeutralEvent, false);
        }
    }

    // ---------- Операция: вливание 200 кг жира пациенту ----------
    public class Recipe_FatInject : Recipe_Surgery
    {
        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            bool ok = false;
            try { ok = FC_FatUtil.QueueInjection(pawn, FC_FatUtil.TankCapacity); }
            catch (Exception e) { Log.Error("[Feed corporation] Ошибка вливания жира: " + e); }
            if (ok)
                Messages.Message("200 kg of fat injected into " + pawn.LabelShort + ". [build 5]", pawn, MessageTypeDefOf.NeutralEvent, false);
            else
                Messages.Message("Could not inject fat: " + pawn.LabelShort + " has no RimRound component.", pawn, MessageTypeDefOf.RejectInput, false);
            // Вливатель уничтожается как ингредиент.
        }
    }

    // ---------- Использование предмета на ДРУГОЙ пешке (ПКМ по предмету) ----------
    public class CompProperties_FatUseOnOthers : CompProperties
    {
        public CompProperties_FatUseOnOthers() { compClass = typeof(Comp_FatUseOnOthers); }
    }

    public class Comp_FatUseOnOthers : ThingComp
    {
        public bool IsExtractor { get { return parent.GetComp<Comp_FatExtractor>() != null; } }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            string label = IsExtractor ? "Choose who extracts fat..." : "Choose who injects fat...";
            yield return new FloatMenuOption(label, delegate { BeginPickOperator(); });
        }

        // Шаг 1: курсором выбираем пешку, которая будет использовать предмет.
        void BeginPickOperator()
        {
            TargetingParameters op = new TargetingParameters();
            op.canTargetPawns = true;
            op.canTargetBuildings = false;
            op.canTargetItems = false;
            op.validator = delegate (TargetInfo t)
            {
                Pawn p = t.Thing as Pawn;
                return p != null && p.Spawned && p.IsColonistPlayerControlled && !p.Downed
                    && p.CanReach(parent, PathEndMode.Touch, Danger.Deadly);
            };
            Find.Targeter.BeginTargeting(op, delegate (LocalTargetInfo t)
            {
                Pawn doer = t.Thing as Pawn;
                if (doer != null) BeginPickPatient(doer);
            });
        }

        // Шаг 2: курсором выбираем пешку, на которой используют предмет.
        void BeginPickPatient(Pawn doer)
        {
            TargetingParameters pt = new TargetingParameters();
            pt.canTargetPawns = true;
            pt.canTargetBuildings = false;
            pt.canTargetItems = false;
            pt.validator = delegate (TargetInfo t)
            {
                Pawn p = t.Thing as Pawn;
                return p != null && p.Spawned && p != doer
                    && p.GetComp<FullnessAndDietStats_ThingComp>() != null
                    && doer.CanReach(p, PathEndMode.Touch, Danger.Deadly);
            };
            Find.Targeter.BeginTargeting(pt, delegate (LocalTargetInfo t)
            {
                Pawn patient = t.Thing as Pawn;
                if (patient == null) return;
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FC_UseFatItemOn"), parent, patient);
                job.count = 1;
                doer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }

    // ---------- Работа: взять предмет, подойти к пациенту, применить ----------
    public class JobDriver_UseFatItemOn : JobDriver
    {
        const int UseTicks = 180;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);

            Toil wait = Toils_General.Wait(UseTicks);
            wait.WithProgressBarToilDelay(TargetIndex.B);
            yield return wait;

            Toil apply = ToilMaker.MakeToil("FC_ApplyFat");
            apply.initAction = delegate { Apply(); };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }

        void Apply()
        {
            try
            {
                Pawn patient = job.targetB.Thing as Pawn;
                if (patient == null || pawn.carryTracker.CarriedThing == null) return;

                Thing dropped;
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out dropped);
                ThingWithComps item = dropped as ThingWithComps;
                if (item == null) return;
                Map map = pawn.Map;
                IntVec3 pos = pawn.Position;

                Comp_FatExtractor tank = item.GetComp<Comp_FatExtractor>();
                if (tank != null)
                {
                    float kg = FC_FatUtil.QueueExtraction(patient, tank.FreeLiters, true);
                    if (kg <= 0f)
                    {
                        Messages.Message("Nothing to extract from " + patient.LabelShort + " (weight is " + FC_FatUtil.TargetWeightKg + " kg or less, or the tank is full).",
                            patient, MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    tank.Liters += kg;
                    Messages.Message(pawn.LabelShort + " extracts " + kg.ToString("F1") + " L of fat from " + patient.LabelShort + ".",
                        patient, MessageTypeDefOf.PositiveEvent, false);
                    if (tank.IsFull)
                    {
                        item.Destroy();
                        FC_FatUtil.SpawnInjector(map, pos);
                        Messages.Message("The fat extractor is full and has become a fat injector.", pawn, MessageTypeDefOf.PositiveEvent, false);
                    }
                }
                else
                {
                    if (FC_FatUtil.QueueInjection(patient, FC_FatUtil.TankCapacity))
                    {
                        item.Destroy();
                        Messages.Message(pawn.LabelShort + " injects 200 kg of fat into " + patient.LabelShort + ".",
                            patient, MessageTypeDefOf.NeutralEvent, false);
                    }
                    else
                        Messages.Message(patient.LabelShort + " cannot receive fat (no RimRound component).", patient, MessageTypeDefOf.RejectInput, false);
                }
            }
            catch (Exception e) { Log.Error("[Feed corporation] Error using fat item on pawn: " + e); }
        }
    }
}
