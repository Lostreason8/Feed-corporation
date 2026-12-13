using RimRound.Comps;   // FullnessAndDietStats_ThingComp, WeightGainRequest (из RimRound.dll)
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Настройки монстра. Заполняются в XML (modExtensions у ThingDef монстра).
    public class FC_FeedingExtension : DefModExtension
    {
        // Сколько "наполнения желудка" RimRound добавляется за удар.
        public float fullnessPerHit = 0.05f;
        // Желудок наполняется только до этой доли от жёсткого предела RimRound (HardLimit).
        public float fullnessLimitFraction = 1.0f;
        // Сколько килограммов веса за удар (через очередь WeightGainRequest).
        public float kilosPerHit = 1.0f;
        // Сколько урона по телу получает сам монстр за удар.
        public float selfDamagePerHit = 2f;
        // Вес (severity RimRound_Weight), выше которого монстр не прибавляет вес. 0 = без предела.
        public float maxWeightSeverity = 0f;
        // Когда здоровье тела упало до этой доли (0..1), монстр исчезает без трупа.
        public float vanishAtHealthPercent = 0.18f;
        // Что и сколько выпадает, когда монстр исчезает (defName предмета; пусто = ничего не выпадает).
        public string dropThingDefName = "";
        public int dropMin = 1;
        public int dropMax = 4;
    }

    // Удар монстра: ничего не ломает, откармливает жертву, но отнимает массу у самого монстра.
    public class Verb_FeedingMelee : Verb_MeleeAttackDamage
    {
        private static HediffDef weightDef;
        private static bool weightDefSearched;
        private static DamageDef massLossDef;
        private static bool massLossDefSearched;

        private static HediffDef WeightDef
        {
            get
            {
                if (!weightDefSearched)
                {
                    weightDefSearched = true;
                    weightDef = DefDatabase<HediffDef>.GetNamedSilentFail("RimRound_Weight");
                }
                return weightDef;
            }
        }

        // Свой урон без крови и ран; если его нет в XML, берём обычный тупой урон.
        private static DamageDef MassLossDef
        {
            get
            {
                if (!massLossDefSearched)
                {
                    massLossDefSearched = true;
                    massLossDef = DefDatabase<DamageDef>.GetNamedSilentFail("FC_MassLoss");
                }
                return massLossDef != null ? massLossDef : DamageDefOf.Blunt;
            }
        }

        protected override DamageWorker.DamageResult ApplyMeleeDamageToTarget(LocalTargetInfo target)
        {
            DamageWorker.DamageResult result = base.ApplyMeleeDamageToTarget(target);

            Pawn monster = CasterPawn;
            Pawn victim = target.Thing as Pawn;
            if (monster == null || victim == null || victim.Dead)
                return result;

            FC_FeedingExtension ext = monster.def.GetModExtension<FC_FeedingExtension>();
            if (ext == null)
                return result;

            FeedVictim(victim, ext);
            CostToMonster(monster, ext);

            return result;
        }

        private static void FeedVictim(Pawn victim, FC_FeedingExtension ext)
        {
            // RimRound работает только с людьми, у которых есть его компонент и хедифф веса.
            if (victim.RaceProps == null || !victim.RaceProps.Humanlike || victim.health == null)
                return;

            try
            {
                FullnessAndDietStats_ThingComp comp = victim.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (comp == null || comp.Disabled)
                    return;

                HediffDef def = WeightDef;
                Hediff weight = def != null ? victim.health.hediffSet.GetFirstHediffOfDef(def) : null;
                if (weight == null)
                    return;

                // 1) Наполнение желудка (то же, что делает RimRound при еде).
                if (ext.fullnessPerHit > 0f)
                {
                    float limit = comp.HardLimit * ext.fullnessLimitFraction;
                    float room = limit - comp.CurrentFullness;
                    float add = ext.fullnessPerHit < room ? ext.fullnessPerHit : room;
                    if (add > 0f)
                    {
                        comp.UpdateRatio(add, 1f);
                        comp.CurrentFullness += add;
                    }
                }

                // 2) Набор веса через очередь RimRound (учитывает перки и множители).
                if (ext.kilosPerHit > 0f && (ext.maxWeightSeverity <= 0f || weight.Severity < ext.maxWeightSeverity))
                {
                    comp.activeWeightGainRequests.Enqueue(
                        new WeightGainRequest(ext.kilosPerHit, Find.TickManager.TicksGame, 0, false));
                }
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Failed to feed victim: " + e, 71920461);
            }
        }

        private static void CostToMonster(Pawn monster, FC_FeedingExtension ext)
        {
            if (ext.selfDamagePerHit <= 0f || monster.Dead || monster.Destroyed)
                return;

            try
            {
                DamageInfo dinfo = new DamageInfo(MassLossDef, ext.selfDamagePerHit, 0f, -1f, null, monster.RaceProps.body.corePart);
                monster.TakeDamage(dinfo);
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Failed to damage monster: " + e, 71920462);
            }
        }
    }

    // Поведение монстра: нападает только когда человек подошёл близко и кормит лежащих.
    public class CompProperties_AlwaysManhunter : CompProperties
    {
        // Монстр нападает, когда человек подошёл ближе этого расстояния (в клетках).
        public float aggroRadius = 10f;
        // Монстр успокаивается, когда рядом нет людей ближе этого расстояния.
        public float calmRadius = 25f;

        public CompProperties_AlwaysManhunter()
        {
            compClass = typeof(Comp_AlwaysManhunter);
        }
    }

    public class Comp_AlwaysManhunter : ThingComp
    {
        // Сколько предметов монстр "несёт" (определяется один раз при появлении, сохраняется в игре).
        private int carriedCount = -1;
        private bool lootDropped;
        // Ставится, когда смертельный удар перехвачен: монстр исчезнет на следующем тике вместе с выпадением предметов.
        private bool pendingVanish;
        // Последнее известное место монстра (нужно, если при смерти игра уже "забыла" карту).
        private Map lastMap;
        private IntVec3 lastPos;

        // Перехватываем удар, который убил бы монстра (например, выстрел из лука с большим уроном),
        // чтобы монстр не умирал "обычной" смертью, а исчезал и ронял предметы.
        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);

            Pawn pawn = parent as Pawn;
            if (pawn == null || pawn.Dead)
                return;

            if (pawn.Spawned)
            {
                lastMap = pawn.Map;
                lastPos = pawn.Position;
            }

            if (pendingVanish)
            {
                absorbed = true;
                return;
            }

            FC_FeedingExtension ext = pawn.def.GetModExtension<FC_FeedingExtension>();
            if (ext == null || ext.vanishAtHealthPercent <= 0f || pawn.health == null)
                return;

            BodyPartRecord core = pawn.RaceProps.body.corePart;
            float max = core.def.GetMaxHealth(pawn);
            if (max <= 0f)
                return;

            float current = pawn.health.hediffSet.GetPartHealth(core);
            if ((current - dinfo.Amount) / max <= ext.vanishAtHealthPercent)
            {
                pendingVanish = true;
                absorbed = true;
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (carriedCount >= 0) return;

            RollCarried();
        }

        private void RollCarried()
        {
            FC_FeedingExtension ext = parent.def.GetModExtension<FC_FeedingExtension>();
            if (ext == null || string.IsNullOrEmpty(ext.dropThingDefName))
            {
                carriedCount = 0;
                return;
            }
            carriedCount = Rand.RangeInclusive(ext.dropMin, ext.dropMax);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref carriedCount, "fcCarriedCount", -1);
            Scribe_Values.Look(ref lootDropped, "fcLootDropped", false);
        }

        public override void CompTick()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead)
                return;

            lastMap = pawn.Map;
            lastPos = pawn.Position;

            // 0) Смертельный удар был перехвачен -> исчезаем и роняем предметы.
            if (pendingVanish)
            {
                Vanish(pawn);
                return;
            }

            // 1) Масса кончилась -> монстр исчезает целиком, без трупа.
            if (pawn.IsHashIntervalTick(30))
            {
                FC_FeedingExtension ext = pawn.def.GetModExtension<FC_FeedingExtension>();
                if (ext != null && ext.vanishAtHealthPercent > 0f && pawn.health != null
                    && pawn.health.summaryHealth.SummaryHealthPercent <= ext.vanishAtHealthPercent)
                {
                    Vanish(pawn);
                    return;
                }
            }

            if (pawn.Downed)
                return;

            CompProperties_AlwaysManhunter props = (CompProperties_AlwaysManhunter)this.props;

            // 2) Продолжает кормить лежащих людей рядом.
            if (pawn.IsHashIntervalTick(60) && TryFeedDownedPawn(pawn, props.aggroRadius))
                return;

            // 3) Агрессия только когда человек подошёл близко.
            if (!pawn.IsHashIntervalTick(30))
                return;

            if (pawn.Faction != null || pawn.mindState == null || pawn.Map == null)
                return;

            bool manhunting = pawn.InMentalState && pawn.MentalStateDef == MentalStateDefOf.ManhunterPermanent;
            if (manhunting)
            {
                if (!AnyHumanlikeNear(pawn, props.calmRadius))
                    pawn.MentalState.RecoverFromState();
                return;
            }

            if (pawn.InMentalState)
                return;

            if (AnyHumanlikeNear(pawn, props.aggroRadius))
                pawn.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent);
        }

        private static bool AnyHumanlikeNear(Pawn monster, float radius)
        {
            float r2 = radius * radius;
            var pawns = monster.Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == monster || p.Dead || p.RaceProps == null || !p.RaceProps.Humanlike)
                    continue;
                if ((p.Position - monster.Position).LengthHorizontalSquared <= r2)
                    return true;
            }
            return false;
        }

        // Ищет ближайшего лежащего человека с RimRound и приказывает монстру бить его дальше.
        private static bool TryFeedDownedPawn(Pawn monster, float radius)
        {
            if (monster.Map == null || monster.Faction != null || monster.jobs == null)
                return false;

            Verse.AI.Job cur = monster.CurJob;
            if (cur != null && cur.def == JobDefOf.AttackMelee)
            {
                Pawn curTarget = cur.targetA.Thing as Pawn;
                if (curTarget != null && !curTarget.Downed)
                    return false;
                if (curTarget != null && curTarget.Downed && cur.killIncappedTarget)
                    return true;
            }

            Pawn best = null;
            float bestDist = radius * radius;
            var pawns = monster.Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == monster || p.Dead || !p.Downed || p.RaceProps == null || !p.RaceProps.Humanlike)
                    continue;
                if (p.TryGetComp<FullnessAndDietStats_ThingComp>() == null)
                    continue;

                float dist = (p.Position - monster.Position).LengthHorizontalSquared;
                if (dist < bestDist && monster.CanReach(p, Verse.AI.PathEndMode.Touch, Danger.Deadly))
                {
                    best = p;
                    bestDist = dist;
                }
            }

            if (best == null)
                return false;

            Verse.AI.Job job = JobMaker.MakeJob(JobDefOf.AttackMelee, best);
            job.killIncappedTarget = true;
            monster.jobs.StartJob(job, Verse.AI.JobCondition.InterruptForced);
            return true;
        }

        // Срабатывает при любом уничтожении монстра: смерть от дальнего оружия, взрыва, огня или исчезновение.
        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);

            Pawn pawn = parent as Pawn;
            if (pawn == null || lootDropped)
                return;

            if (Prefs.DevMode)
                Log.Message("[Feed corporation] Monster destroyed: mode=" + mode + ", dead=" + pawn.Dead + ", carried=" + carriedCount + ", map=" + (previousMap != null));

            // Игра убирает убитого монстра без трупа либо как KillFinalize, либо как Vanish (по логу: mode=Vanish, dead=False),
            // поэтому дроп разрешён в обоих случаях. Другие способы уничтожения (например, перенос в другую карту) не считаем.
            if (mode != DestroyMode.KillFinalize && mode != DestroyMode.Vanish)
                return;
            if (carriedCount <= 0)
                return;

            // В логе при смерти от выстрела карта была пустой (map=False) -> берём последнее известное место.
            Map map = previousMap != null ? previousMap : lastMap;
            IntVec3 pos = previousMap != null ? parent.Position : lastPos;
            if (map == null || !Find.Maps.Contains(map))
                return;

            lootDropped = true;
            FC_FeedingExtension ext = pawn.def.GetModExtension<FC_FeedingExtension>();
            DropLoot(ext, map, pos, carriedCount);
        }

        // Выбрасывает предметы, которые нёс монстр, на место его смерти.
        private static void DropLoot(FC_FeedingExtension ext, Map map, IntVec3 pos, int count)
        {
            if (ext == null || map == null || string.IsNullOrEmpty(ext.dropThingDefName)) return;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(ext.dropThingDefName);
            if (def == null)
            {
                Log.ErrorOnce("[Feed corporation] Drop item not found: " + ext.dropThingDefName, 71920464);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                Thing item = ThingMaker.MakeThing(def);
                GenPlace.TryPlaceThing(item, pos, map, ThingPlaceMode.Near);
            }
        }

        private void Vanish(Pawn pawn)
        {
            try
            {
                // Запоминаем место ДО смерти (после Kill пешка уже не на карте)
                Map map = pawn.Map;
                IntVec3 pos = pawn.Position;
                FC_FeedingExtension ext = pawn.def.GetModExtension<FC_FeedingExtension>();
                if (carriedCount < 0) RollCarried();
                int count = carriedCount;
                bool alreadyDropped = lootDropped;
                lootDropped = true; // чтобы PostDestroy не выбросил предметы второй раз

                pawn.Kill(null);
                Corpse corpse = pawn.Corpse;
                if (corpse != null && !corpse.Destroyed)
                    corpse.Destroy(DestroyMode.Vanish);

                if (!alreadyDropped && count > 0)
                    DropLoot(ext, map, pos, count);
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Failed to remove monster: " + e, 71920463);
            }
        }
    }
}
