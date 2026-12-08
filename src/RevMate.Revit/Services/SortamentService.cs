using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using RevMate.Core.Sortaments;
using RevMate.Revit.Infrastructure;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Чтение, проверка и замена каталогов PipeSegment.
    /// Сервис не зависит от UI и позже переиспользуется MCP-мостом.
    /// </summary>
    public sealed class SortamentService
    {
        private const double Tolerance = 0.0000001;
        private const string TransactionGroupName = "RevMate: сортаменты труб";
        private const string TransactionName = "Сортаменты труб";

        public ForgeTypeId GetPipeSizeUnitId(Document document)
        {
            if (document == null)
            {
                throw new SortamentException("Не открыт документ Revit.");
            }

            FormatOptions options = document.GetUnits().GetFormatOptions(SpecTypeId.PipeSize);
            return options.GetUnitTypeId();
        }

        public string GetUnitName(ForgeTypeId unitId)
        {
            try
            {
                return UnitUtils.GetTypeCatalogStringForUnit(unitId);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Загружает все сортаменты и размеры за один проход по трубам.
        /// </summary>
        public SortamentCatalog LoadCatalog(Document document, ForgeTypeId unitId)
        {
            if (document == null)
            {
                throw new SortamentException("Не открыт документ Revit.");
            }

            Dictionary<long, List<PipeUsage>> pipeIndex = BuildPipeUsageIndex(document);
            SortamentCatalog catalog = new SortamentCatalog
            {
                DocumentTitle = document.Title,
                UnitName = GetUnitName(unitId),
                IsReadOnly = document.IsReadOnly,
                IsWorkshared = document.IsWorkshared
            };

            foreach (PipeSegment segment in new FilteredElementCollector(document)
                         .OfClass(typeof(PipeSegment))
                         .Cast<PipeSegment>())
            {
                long segmentId = GetIdValue(segment.Id);
                Material material = document.GetElement(segment.MaterialId) as Material;
                PipeScheduleType schedule = document.GetElement(segment.ScheduleTypeId) as PipeScheduleType;

                List<PipeUsage> usages;
                if (!pipeIndex.TryGetValue(segmentId, out usages))
                {
                    usages = new List<PipeUsage>();
                }

                SortamentSegment item = new SortamentSegment
                {
                    Id = segmentId,
                    Name = segment.Name,
                    MaterialName = material?.Name,
                    ScheduleName = schedule?.Name,
                    UsedPipeCount = usages.Count
                };

                foreach (SizeSnapshot snapshot in GetSizeSnapshots(segment))
                {
                    item.Sizes.Add(ToDisplaySize(snapshot, unitId, usages));
                }

                item.SizeCount = item.Sizes.Count;
                catalog.Segments.Add(item);
            }

            catalog.Segments.Sort((left, right) =>
                string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase));

            return catalog;
        }

        /// <summary>
        /// Проверяет предлагаемое состояние сортамента и строит план без записи.
        /// </summary>
        public SortamentChangePlan Preview(Document document, SortamentEdit edit, ForgeTypeId unitId)
        {
            if (document == null)
            {
                throw new SortamentException("Не открыт документ Revit.");
            }

            if (edit == null)
            {
                throw new SortamentException("Не передано изменение сортамента.");
            }

            PipeSegment segment = GetSegment(document, edit.SegmentId);
            List<SizeSnapshot> originalSizes = GetSizeSnapshots(segment);
            List<SizeSnapshot> requestedSizes = BuildRequestedSizes(edit.Sizes, unitId);
            List<PipeUsage> pipeUsages = GetPipeUsages(document, segment.Id);

            ValidateRequestedSizes(originalSizes, requestedSizes, pipeUsages);

            SortamentChangePlan plan = new SortamentChangePlan
            {
                SegmentId = edit.SegmentId,
                SegmentName = segment.Name,
                OriginalSizes = originalSizes
                    .Select(size => ToDisplaySize(size, unitId, pipeUsages))
                    .ToList(),
                RequestedSizes = requestedSizes
                    .Select(size => ToDisplaySize(size, unitId, pipeUsages))
                    .ToList(),
                UsedPipeCount = pipeUsages.Count,
                CatalogHash = ComputeCatalogHash(segment)
            };

            plan.HasChanges = HasChanges(originalSizes, requestedSizes);
            plan.RequiresReplacement = plan.HasChanges;
            plan.RoutingPreferenceRuleCount = CountRoutingPreferenceRules(document, segment.Id);
            if (plan.RoutingPreferenceRuleCount == 0)
            {
                plan.Warnings.Add("Не найдено Routing Preferences, ссылающихся на этот PipeSegment.");
            }

            BuildChangeItems(plan, originalSizes, requestedSizes, pipeUsages, unitId);
            plan.Blockers.AddRange(GetWorksharingBlockers(document, segment, pipeUsages));
            return plan;
        }

        /// <summary>
        /// Строит планы для всех изменений и сразу отбрасывает набор,
        /// если найден worksharing-блокер. Используется окном и MCP-мостом.
        /// </summary>
        public IReadOnlyList<SortamentChangePlan> PreviewAll(
            Document document,
            IReadOnlyList<SortamentEdit> edits,
            ForgeTypeId unitId)
        {
            if (document == null)
            {
                throw new SortamentException("Не открыт документ Revit.");
            }

            List<SortamentChangePlan> plans = new List<SortamentChangePlan>();
            if (edits == null || edits.Count == 0)
            {
                return plans;
            }

            foreach (SortamentEdit edit in edits)
            {
                plans.Add(Preview(document, edit, unitId));
            }

            List<SortamentWorksharingBlocker> blockers = plans
                .SelectMany(plan => plan.Blockers)
                .ToList();

            if (blockers.Count > 0)
            {
                throw new SortamentException(BuildBlockersMessage(blockers));
            }

            return plans;
        }

        /// <summary>
        /// Применяет все изменённые сортаменты одной транзакционной группой.
        /// </summary>
        public SortamentApplyResult ApplyAll(
            Document document,
            IReadOnlyList<SortamentEdit> edits,
            ForgeTypeId unitId)
        {
            if (document == null)
            {
                throw new SortamentException("Не открыт документ Revit.");
            }

            if (document.IsReadOnly)
            {
                throw new SortamentException("Документ открыт только для чтения.");
            }

            if (edits == null || edits.Count == 0)
            {
                return new SortamentApplyResult();
            }

            List<SortamentChangePlan> plans = PreviewAll(document, edits, unitId).ToList();
            List<SortamentChangePlan> changedPlans = plans
                .Where(plan => plan.HasChanges)
                .ToList();

            SortamentApplyResult applyResult = new SortamentApplyResult();
            if (changedPlans.Count == 0)
            {
                applyResult.Details.Add("Изменений не обнаружено.");
                return applyResult;
            }

            using (TransactionGroup group = new TransactionGroup(document, TransactionGroupName))
            {
                if (group.Start() != TransactionStatus.Started)
                {
                    throw new SortamentException("Не удалось начать TransactionGroup.");
                }

                try
                {
                    foreach (SortamentChangePlan plan in changedPlans)
                    {
                        SortamentResult segmentResult = new SortamentResult
                        {
                            OriginalSegmentId = plan.SegmentId,
                            OriginalSegmentName = plan.SegmentName
                        };

                        using (Transaction transaction = new Transaction(
                                   document,
                                   TransactionName + ": " + plan.SegmentName))
                        {
                            if (transaction.Start() != TransactionStatus.Started)
                            {
                                throw new SortamentException("Не удалось начать транзакцию.");
                            }

                            ApplyPlan(document, plan, unitId, segmentResult);

                            if (transaction.Commit() != TransactionStatus.Committed)
                            {
                                throw new SortamentException("Транзакция не была зафиксирована.");
                            }
                        }

                        MergeResult(applyResult, segmentResult);
                    }

                    if (group.Assimilate() != TransactionStatus.Committed)
                    {
                        throw new SortamentException("TransactionGroup не был зафиксирован.");
                    }
                }
                catch (Exception ex)
                {
                    bool rolledBack = TryRollback(group);
                    Logger.Error("Сортаменты: применение не удалось: " + ex);
                    throw new SortamentException(
                        ex.Message + (rolledBack
                            ? " Изменения отменены."
                            : " Откат не подтверждён; проверьте состояние модели вручную."),
                        ex);
                }
            }

            return applyResult;
        }

        private void ApplyPlan(
            Document document,
            SortamentChangePlan plan,
            ForgeTypeId unitId,
            SortamentResult result)
        {
            PipeSegment originalSegment = GetSegment(document, plan.SegmentId);
            string currentHash = ComputeCatalogHash(originalSegment);
            if (!string.Equals(currentHash, plan.CatalogHash, StringComparison.Ordinal))
            {
                throw new SortamentException(
                    "Каталог изменился после проверки. Закройте окно и откройте сортаменты заново.");
            }

            List<SizeSnapshot> originalSizes = GetSizeSnapshots(originalSegment);
            List<SizeSnapshot> requestedSizes = BuildRequestedSizes(plan.RequestedSizes, unitId);
            List<PipeUsage> pipeUsages = GetPipeUsages(document, originalSegment.Id);
            ValidateRequestedSizes(originalSizes, requestedSizes, pipeUsages);

            List<SortamentWorksharingBlocker> blockers = GetWorksharingBlockers(
                document,
                originalSegment,
                pipeUsages);
            if (blockers.Count > 0)
            {
                throw new SortamentException(BuildBlockersMessage(blockers));
            }

            string originalName = originalSegment.Name;
            ElementId oldScheduleId = originalSegment.ScheduleTypeId;
            PipeScheduleType oldSchedule = document.GetElement(oldScheduleId) as PipeScheduleType;
            string oldScheduleName = oldSchedule?.Name;

            result.AddedSizeCount = plan.AddedSizeCount;
            result.UpdatedSizeCount = plan.UpdatedSizeCount;
            result.RemovedSizeCount = plan.RemovedSizeCount;

            bool usedCopy;
            PipeSegment newSegment = CopyAndUpdateSegment(
                document,
                originalSegment,
                originalSizes,
                requestedSizes,
                unitId,
                out usedCopy);

            string temporaryName = GetNextNumberedName(
                document,
                typeof(PipeSegment),
                GetSegmentBaseName(document, originalName));
            newSegment.Name = temporaryName;

            result.UpdatedRoutingPreferenceCount = ReplaceRoutingPreferences(
                document,
                originalSegment.Id,
                newSegment.Id,
                result);

            MigratePipes(
                document,
                originalSegment.Id,
                newSegment.Id,
                pipeUsages,
                requestedSizes,
                result);

            VerifySegmentCatalog(newSegment, requestedSizes, unitId, "после переноса труб");

            DeleteSegment(document, originalSegment, result);
            RenameSegment(newSegment, originalName, result);
            CleanupScheduleType(document, newSegment, oldScheduleId, oldScheduleName, result);

            result.FinalSegmentId = GetIdValue(newSegment.Id);
            result.FinalSegmentName = newSegment.Name;
            result.UsedReplacement = true;
            result.Details.Add(usedCopy
                ? "Создана копия PipeSegment, каталог обновлён."
                : "Создан заменяющий PipeSegment с исходным материалом.");
        }

        private PipeSegment CopyAndUpdateSegment(
            Document document,
            PipeSegment originalSegment,
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes,
            ForgeTypeId unitId,
            out bool usedCopy)
        {
            usedCopy = false;
            PipeSegment copiedSegment = TryCopySegment(document, originalSegment, originalSizes, unitId);
            if (copiedSegment != null)
            {
                usedCopy = true;
                ApplyCatalogChanges(document, copiedSegment, originalSizes, requestedSizes, unitId);
                return copiedSegment;
            }

            if (!IsUsableElementId(originalSegment.MaterialId))
            {
                throw new SortamentException(
                    "Не удалось скопировать PipeSegment: у исходного сегмента нет материала.");
            }

            return CreateSegmentWithOriginalMaterial(
                document,
                originalSegment,
                requestedSizes,
                unitId);
        }

        private PipeSegment TryCopySegment(
            Document document,
            PipeSegment originalSegment,
            List<SizeSnapshot> originalSizes,
            ForgeTypeId unitId)
        {
            SubTransaction transaction = new SubTransaction(document);
            try
            {
                if (transaction.Start() != TransactionStatus.Started)
                {
                    return null;
                }

                using (CopyPasteOptions options = new CopyPasteOptions())
                {
                    options.SetDuplicateTypeNamesHandler(new UseDestinationTypesHandler());
                    ICollection<ElementId> copiedIds = ElementTransformUtils.CopyElements(
                        document,
                        new List<ElementId> { originalSegment.Id },
                        document,
                        Transform.Identity,
                        options);

                    List<PipeSegment> copiedSegments = copiedIds
                        .Where(id => id != originalSegment.Id)
                        .Select(id => document.GetElement(id) as PipeSegment)
                        .Where(segment => segment != null && segment.IsValidObject)
                        .ToList();

                    if (copiedSegments.Count != 1)
                    {
                        transaction.RollBack();
                        return null;
                    }

                    PipeSegment copiedSegment = copiedSegments[0];
                    document.Regenerate();

                    if (!AreSameElementId(originalSegment.MaterialId, copiedSegment.MaterialId))
                    {
                        transaction.RollBack();
                        return null;
                    }

                    List<SizeSnapshot> copiedSizes = GetSizeSnapshots(copiedSegment);
                    if (CountSizeMismatches(copiedSizes, originalSizes) > 0)
                    {
                        transaction.RollBack();
                        return null;
                    }

                    copiedSegment.Description = originalSegment.Description;
                    copiedSegment.Roughness = originalSegment.Roughness;
                    VerifySegmentCatalog(copiedSegment, originalSizes, unitId, "копия до изменений");

                    if (transaction.Commit() != TransactionStatus.Committed)
                    {
                        return null;
                    }

                    return copiedSegment;
                }
            }
            catch (Exception ex)
            {
                if (transaction.HasStarted())
                {
                    transaction.RollBack();
                }

                Logger.Warn("Сортаменты: копирование PipeSegment не удалось: " + ex.Message);
                return null;
            }
        }

        private PipeSegment CreateSegmentWithOriginalMaterial(
            Document document,
            PipeSegment originalSegment,
            List<SizeSnapshot> requestedSizes,
            ForgeTypeId unitId)
        {
            PipeScheduleType originalSchedule =
                document.GetElement(originalSegment.ScheduleTypeId) as PipeScheduleType;
            PipeScheduleType newSchedule = CreateReplacementSchedule(document, originalSchedule);

            List<MEPSize> mepSizes = new List<MEPSize>();
            try
            {
                foreach (SizeSnapshot size in requestedSizes)
                {
                    mepSizes.Add(CreateMepSize(size));
                }

                PipeSegment newSegment = PipeSegment.Create(
                    document,
                    originalSegment.MaterialId,
                    newSchedule.Id,
                    mepSizes);

                document.Regenerate();
                newSegment.Description = originalSegment.Description;
                newSegment.Roughness = originalSegment.Roughness;

                if (!AreSameElementId(originalSegment.MaterialId, newSegment.MaterialId))
                {
                    throw new SortamentException("Материал нового PipeSegment отличается от исходного.");
                }

                VerifySegmentCatalog(newSegment, requestedSizes, unitId, "создание замены");
                return newSegment;
            }
            finally
            {
                foreach (MEPSize size in mepSizes)
                {
                    size.Dispose();
                }
            }
        }

        private PipeScheduleType CreateReplacementSchedule(
            Document document,
            PipeScheduleType originalSchedule)
        {
            string baseName = string.IsNullOrWhiteSpace(originalSchedule?.Name)
                ? "PipeSchedule"
                : originalSchedule.Name;
            string scheduleName = GetNextNumberedName(document, typeof(PipeScheduleType), baseName);

            if (originalSchedule != null)
            {
                PipeScheduleType duplicated = originalSchedule.Duplicate(scheduleName) as PipeScheduleType;
                if (duplicated == null)
                {
                    throw new SortamentException("Не удалось создать копию PipeScheduleType.");
                }

                return duplicated;
            }

            PipeScheduleType created = PipeScheduleType.Create(document, scheduleName);
            if (created == null)
            {
                throw new SortamentException("Не удалось создать PipeScheduleType.");
            }

            return created;
        }

        private void ApplyCatalogChanges(
            Document document,
            PipeSegment segment,
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes,
            ForgeTypeId unitId)
        {
            List<SizeSnapshot> sizesToRemove = originalSizes
                .Where(original =>
                {
                    SizeSnapshot requested = FindSize(requestedSizes, original.NominalDiameter);
                    return requested == null || !IsSameSize(original, requested);
                })
                .ToList();

            List<SizeSnapshot> sizesToAdd = requestedSizes
                .Where(requested =>
                {
                    SizeSnapshot original = FindSize(originalSizes, requested.NominalDiameter);
                    return original == null || !IsSameSize(original, requested);
                })
                .ToList();

            SizeSnapshot temporarySize = null;
            if (sizesToRemove.Count > 0 && sizesToRemove.Count >= segment.SizeCount)
            {
                temporarySize = CreateTemporarySize(originalSizes, requestedSizes);
                using (MEPSize mepSize = CreateMepSize(temporarySize))
                {
                    segment.AddSize(mepSize);
                }

                document.Regenerate();
            }

            foreach (SizeSnapshot size in sizesToRemove)
            {
                segment.RemoveSize(size.NominalDiameter);
            }

            if (sizesToRemove.Count > 0)
            {
                document.Regenerate();
                foreach (SizeSnapshot size in sizesToRemove)
                {
                    if (FindSize(GetSizeSnapshots(segment), size.NominalDiameter) != null)
                    {
                        throw new SortamentException(
                            "Не удалось удалить размер DN=" + FormatNumber(size.NominalDiameter) + ".");
                    }
                }
            }

            foreach (SizeSnapshot size in sizesToAdd)
            {
                using (MEPSize mepSize = CreateMepSize(size))
                {
                    segment.AddSize(mepSize);
                }
            }

            if (sizesToAdd.Count > 0)
            {
                document.Regenerate();
            }

            if (temporarySize != null)
            {
                segment.RemoveSize(temporarySize.NominalDiameter);
                document.Regenerate();
            }

            VerifySegmentCatalog(segment, requestedSizes, unitId, "после обновления каталога");
        }

        private SizeSnapshot CreateTemporarySize(
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes)
        {
            double nominalDiameter = originalSizes
                .Concat(requestedSizes)
                .Select(size => size.NominalDiameter)
                .DefaultIfEmpty(1.0)
                .Max() + 1.0;

            while (FindSize(originalSizes, nominalDiameter) != null ||
                   FindSize(requestedSizes, nominalDiameter) != null)
            {
                nominalDiameter += 1.0;
            }

            return new SizeSnapshot
            {
                NominalDiameter = nominalDiameter,
                InnerDiameter = nominalDiameter * 0.9,
                OuterDiameter = nominalDiameter * 1.1,
                WallThickness = nominalDiameter * 0.1,
                UsedInSizeLists = true,
                UsedInSizing = true
            };
        }

        private int ReplaceRoutingPreferences(
            Document document,
            ElementId originalSegmentId,
            ElementId newSegmentId,
            SortamentResult result)
        {
            int replacedCount = 0;

            foreach (PipeType pipeType in new FilteredElementCollector(document)
                         .OfClass(typeof(PipeType))
                         .Cast<PipeType>())
            {
                RoutingPreferenceManager manager = pipeType.RoutingPreferenceManager;
                if (manager == null || !manager.IsValidObject)
                {
                    continue;
                }

                List<int> indexes = GetRoutingRuleIndexes(manager, originalSegmentId);
                for (int i = indexes.Count - 1; i >= 0; i--)
                {
                    int index = indexes[i];
                    RoutingPreferenceRule oldRule =
                        manager.GetRule(RoutingPreferenceRuleGroupType.Segments, index);
                    if (oldRule == null || oldRule.MEPPartId != originalSegmentId)
                    {
                        continue;
                    }

                    RoutingPreferenceRule newRule =
                        new RoutingPreferenceRule(newSegmentId, oldRule.Description);

                    for (int criterionIndex = 0; criterionIndex < oldRule.NumberOfCriteria; criterionIndex++)
                    {
                        RoutingCriterionBase criterion = oldRule.GetCriterion(criterionIndex);
                        if (criterion is PrimarySizeCriterion primaryCriterion)
                        {
                            newRule.AddCriterion(new PrimarySizeCriterion(
                                primaryCriterion.MinimumSize,
                                primaryCriterion.MaximumSize));
                        }
                        else if (criterion != null)
                        {
                            newRule.AddCriterion(criterion);
                        }
                    }

                    manager.RemoveRule(RoutingPreferenceRuleGroupType.Segments, index);
                    manager.AddRule(RoutingPreferenceRuleGroupType.Segments, newRule, index);
                    replacedCount++;
                }
            }

            if (replacedCount == 0)
            {
                result.Warnings.Add("Не найдено Routing Preferences, ссылающихся на исходный PipeSegment.");
            }

            return replacedCount;
        }

        private void MigratePipes(
            Document document,
            ElementId originalSegmentId,
            ElementId newSegmentId,
            List<PipeUsage> pipeUsages,
            List<SizeSnapshot> requestedSizes,
            SortamentResult result)
        {
            foreach (PipeUsage usage in pipeUsages)
            {
                Pipe pipe = document.GetElement(usage.PipeId) as Pipe;
                if (pipe == null || !pipe.IsValidObject)
                {
                    throw new SortamentException("Труба стала недействительной до замены сегмента.");
                }

                Parameter segmentParameter = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SEGMENT_PARAM);
                if (segmentParameter == null || segmentParameter.IsReadOnly)
                {
                    throw new SortamentException("Параметр Pipe Segment трубы недоступен для изменения.");
                }

                bool segmentSet = segmentParameter.Set(newSegmentId);
                if (!segmentSet && segmentParameter.AsElementId() != newSegmentId)
                {
                    throw new SortamentException("Не удалось назначить новый PipeSegment трубе.");
                }
            }

            document.Regenerate();

            foreach (PipeUsage usage in pipeUsages)
            {
                Pipe pipe = document.GetElement(usage.PipeId) as Pipe;
                if (pipe == null || !pipe.IsValidObject)
                {
                    throw new SortamentException("Труба стала недействительной после назначения сегмента.");
                }

                SizeSnapshot requestedSize = FindSize(requestedSizes, usage.NominalDiameter);
                if (requestedSize == null)
                {
                    throw new SortamentException("Для трубы не найден номинальный размер в новом сегменте.");
                }

                Parameter diameterParameter = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diameterParameter == null || diameterParameter.IsReadOnly)
                {
                    throw new SortamentException("Параметр Diameter трубы недоступен для изменения.");
                }

                bool diameterSet = diameterParameter.Set(requestedSize.NominalDiameter);
                if (!diameterSet &&
                    !IsNearlyEqual(diameterParameter.AsDouble(), requestedSize.NominalDiameter))
                {
                    throw new SortamentException("Не удалось назначить номинальный размер трубе.");
                }
            }

            document.Regenerate();

            foreach (PipeUsage usage in pipeUsages)
            {
                Pipe pipe = document.GetElement(usage.PipeId) as Pipe;
                if (pipe == null || !pipe.IsValidObject)
                {
                    throw new SortamentException("Проверка трубы после замены не выполнена.");
                }

                Parameter segmentParameter = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SEGMENT_PARAM);
                Parameter diameterParameter = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                ElementId assignedSegmentId = segmentParameter?.AsElementId();
                double assignedDiameter = diameterParameter?.AsDouble() ?? double.NaN;

                if (assignedSegmentId == null ||
                    assignedSegmentId != newSegmentId ||
                    double.IsNaN(assignedDiameter) ||
                    !IsNearlyEqual(assignedDiameter, usage.NominalDiameter))
                {
                    throw new SortamentException("Проверка результата переноса трубы не пройдена.");
                }

                result.MigratedPipeCount++;
            }
        }

        private void DeleteSegment(
            Document document,
            PipeSegment segment,
            SortamentResult result)
        {
            ElementId segmentId = segment.Id;
            document.Delete(segmentId);
            if (document.GetElement(segmentId) != null)
            {
                throw new SortamentException("Старый PipeSegment не удалился.");
            }

            result.OldSegmentDeleted = true;
        }

        private void RenameSegment(
            PipeSegment segment,
            string name,
            SortamentResult result)
        {
            try
            {
                segment.Name = name;
                if (!string.Equals(segment.Name, name, StringComparison.Ordinal))
                {
                    result.Warnings.Add("Не удалось вернуть исходное имя PipeSegment: " + name);
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add("Не удалось вернуть исходное имя PipeSegment: " + ex.Message);
            }
        }

        private void CleanupScheduleType(
            Document document,
            PipeSegment newSegment,
            ElementId oldScheduleId,
            string oldScheduleName,
            SortamentResult result)
        {
            if (oldScheduleId == null || oldScheduleId == ElementId.InvalidElementId)
            {
                return;
            }

            if (AreSameElementId(oldScheduleId, newSegment.ScheduleTypeId))
            {
                return;
            }

            bool oldScheduleExists = document.GetElement(oldScheduleId) != null;
            if (oldScheduleExists)
            {
                bool stillUsed = new FilteredElementCollector(document)
                    .OfClass(typeof(PipeSegment))
                    .Cast<PipeSegment>()
                    .Any(segment => AreSameElementId(segment.ScheduleTypeId, oldScheduleId));

                if (stillUsed)
                {
                    result.Warnings.Add(
                        "Старый PipeScheduleType используется другими сегментами и не удалён.");
                    return;
                }

                try
                {
                    document.Delete(oldScheduleId);
                    result.Details.Add("Удалён неиспользуемый PipeScheduleType.");
                }
                catch (Exception ex)
                {
                    result.Warnings.Add(
                        "Не удалось удалить неиспользуемый PipeScheduleType: " + ex.Message);
                    return;
                }
            }

            if (!string.IsNullOrWhiteSpace(oldScheduleName))
            {
                PipeScheduleType newSchedule =
                    document.GetElement(newSegment.ScheduleTypeId) as PipeScheduleType;
                if (newSchedule != null)
                {
                    try
                    {
                        newSchedule.Name = oldScheduleName;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add(
                            "Не удалось переименовать новый PipeScheduleType: " + ex.Message);
                    }
                }
            }
        }

        private void VerifySegmentCatalog(
            PipeSegment segment,
            List<SizeSnapshot> expectedSizes,
            ForgeTypeId unitId,
            string phase)
        {
            List<SizeSnapshot> actualSizes = GetSizeSnapshots(segment);
            int mismatches = CountSizeMismatches(actualSizes, expectedSizes);
            if (mismatches > 0)
            {
                throw new SortamentException(
                    "Проверка каталога не пройдена на этапе: " + phase + ".");
            }
        }

        private List<SizeSnapshot> BuildRequestedSizes(
            IEnumerable<SortamentSize> rows,
            ForgeTypeId unitId)
        {
            List<SizeSnapshot> result = new List<SizeSnapshot>();
            if (rows == null)
            {
                return result;
            }

            foreach (SortamentSize row in rows)
            {
                if (row == null)
                {
                    continue;
                }

                double nominalDiameter = UnitUtils.ConvertToInternalUnits(
                    row.NominalDiameter, unitId);
                double outerDiameter = UnitUtils.ConvertToInternalUnits(
                    row.OuterDiameter, unitId);
                double wallThickness = UnitUtils.ConvertToInternalUnits(
                    row.WallThickness, unitId);

                result.Add(new SizeSnapshot
                {
                    NominalDiameter = nominalDiameter,
                    OuterDiameter = outerDiameter,
                    InnerDiameter = outerDiameter - 2.0 * wallThickness,
                    WallThickness = wallThickness,
                    UsedInSizeLists = row.UsedInSizeLists,
                    UsedInSizing = row.UsedInSizing
                });
            }

            return result;
        }

        private static void ValidateRequestedSizes(
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes,
            List<PipeUsage> pipeUsages)
        {
            if (requestedSizes.Count == 0)
            {
                throw new SortamentException("В сортаменте должен остаться хотя бы один размер.");
            }

            foreach (SizeSnapshot size in requestedSizes)
            {
                if (!IsFinitePositive(size.NominalDiameter) ||
                    !IsFinitePositive(size.OuterDiameter) ||
                    !IsFinitePositive(size.WallThickness) ||
                    !IsFinitePositive(size.InnerDiameter))
                {
                    throw new SortamentException("Все размеры должны быть положительными числами.");
                }

                if (!IsNearlyEqual(
                        size.InnerDiameter,
                        size.OuterDiameter - 2.0 * size.WallThickness))
                {
                    throw new SortamentException("Внутренний диаметр не соответствует толщине стенки.");
                }

                if (requestedSizes.Count(item =>
                        IsNearlyEqual(item.NominalDiameter, size.NominalDiameter)) > 1)
                {
                    throw new SortamentException("Номинальные диаметры должны быть уникальными.");
                }
            }

            foreach (SizeSnapshot original in originalSizes)
            {
                if (FindSize(requestedSizes, original.NominalDiameter) != null)
                {
                    continue;
                }

                if (pipeUsages.Any(usage =>
                        IsNearlyEqual(usage.NominalDiameter, original.NominalDiameter)))
                {
                    throw new SortamentException(
                        "Нельзя удалить DN " + FormatNumber(original.NominalDiameter) +
                        ": он используется трубами в модели.");
                }
            }
        }

        private static bool HasChanges(
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes)
        {
            if (originalSizes.Count != requestedSizes.Count)
            {
                return true;
            }

            foreach (SizeSnapshot original in originalSizes)
            {
                SizeSnapshot requested = FindSize(requestedSizes, original.NominalDiameter);
                if (requested == null || !IsSameSize(original, requested))
                {
                    return true;
                }
            }

            return false;
        }

        private static void BuildChangeItems(
            SortamentChangePlan plan,
            List<SizeSnapshot> originalSizes,
            List<SizeSnapshot> requestedSizes,
            List<PipeUsage> pipeUsages,
            ForgeTypeId unitId)
        {
            foreach (SizeSnapshot original in originalSizes)
            {
                SizeSnapshot requested = FindSize(requestedSizes, original.NominalDiameter);
                if (requested == null)
                {
                    plan.Changes.Add(new SortamentSizeChange
                    {
                        Operation = "remove",
                        PreviousSize = ToDisplaySize(original, unitId, pipeUsages)
                    });
                    plan.RemovedSizeCount++;
                    continue;
                }

                if (!IsSameSize(original, requested))
                {
                    plan.Changes.Add(new SortamentSizeChange
                    {
                        Operation = "update",
                        Size = ToDisplaySize(requested, unitId, pipeUsages),
                        PreviousSize = ToDisplaySize(original, unitId, pipeUsages)
                    });
                    plan.UpdatedSizeCount++;
                }
            }

            foreach (SizeSnapshot requested in requestedSizes)
            {
                if (FindSize(originalSizes, requested.NominalDiameter) == null)
                {
                    plan.Changes.Add(new SortamentSizeChange
                    {
                        Operation = "add",
                        Size = ToDisplaySize(requested, unitId, pipeUsages)
                    });
                    plan.AddedSizeCount++;
                }
            }

            plan.Changes.Sort((left, right) =>
                GetChangeNominalDiameter(left).CompareTo(GetChangeNominalDiameter(right)));
        }

        private static double GetChangeNominalDiameter(SortamentSizeChange change)
        {
            if (change.Size != null)
            {
                return change.Size.NominalDiameter;
            }

            return change.PreviousSize?.NominalDiameter ?? 0.0;
        }

        private static SortamentSize ToDisplaySize(
            SizeSnapshot size,
            ForgeTypeId unitId,
            List<PipeUsage> pipeUsages)
        {
            int usedPipeCount = pipeUsages.Count(usage =>
                IsNearlyEqual(usage.NominalDiameter, size.NominalDiameter));

            return new SortamentSize
            {
                NominalDiameter = UnitUtils.ConvertFromInternalUnits(size.NominalDiameter, unitId),
                OuterDiameter = UnitUtils.ConvertFromInternalUnits(size.OuterDiameter, unitId),
                WallThickness = UnitUtils.ConvertFromInternalUnits(size.WallThickness, unitId),
                UsedInSizeLists = size.UsedInSizeLists,
                UsedInSizing = size.UsedInSizing,
                IsExisting = true,
                UsedPipeCount = usedPipeCount
            };
        }

        private static List<SizeSnapshot> GetSizeSnapshots(PipeSegment segment)
        {
            List<SizeSnapshot> result = new List<SizeSnapshot>();
            foreach (MEPSize size in segment.GetSizes())
            {
                using (size)
                {
                    if (size == null || !size.IsValidObject)
                    {
                        continue;
                    }

                    result.Add(new SizeSnapshot
                    {
                        NominalDiameter = size.NominalDiameter,
                        OuterDiameter = size.OuterDiameter,
                        InnerDiameter = size.InnerDiameter,
                        WallThickness = (size.OuterDiameter - size.InnerDiameter) / 2.0,
                        UsedInSizeLists = size.UsedInSizeLists,
                        UsedInSizing = size.UsedInSizing
                    });
                }
            }

            result.Sort((left, right) => left.NominalDiameter.CompareTo(right.NominalDiameter));
            return result;
        }

        private static List<PipeUsage> GetPipeUsages(Document document, ElementId segmentId)
        {
            List<PipeUsage> result = new List<PipeUsage>();
            foreach (Pipe pipe in new FilteredElementCollector(document)
                         .OfClass(typeof(Pipe))
                         .Cast<Pipe>())
            {
                Parameter segmentParameter =
                    pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SEGMENT_PARAM);
                if (segmentParameter == null || segmentParameter.AsElementId() != segmentId)
                {
                    continue;
                }

                Parameter diameterParameter =
                    pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diameterParameter == null)
                {
                    continue;
                }

                double nominalDiameter = diameterParameter.AsDouble();
                if (!IsFinitePositive(nominalDiameter))
                {
                    continue;
                }

                result.Add(new PipeUsage
                {
                    PipeId = pipe.Id,
                    NominalDiameter = nominalDiameter
                });
            }

            return result;
        }

        private static Dictionary<long, List<PipeUsage>> BuildPipeUsageIndex(Document document)
        {
            Dictionary<long, List<PipeUsage>> result =
                new Dictionary<long, List<PipeUsage>>();

            foreach (Pipe pipe in new FilteredElementCollector(document)
                         .OfClass(typeof(Pipe))
                         .Cast<Pipe>())
            {
                Parameter segmentParameter =
                    pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SEGMENT_PARAM);
                Parameter diameterParameter =
                    pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);

                ElementId segmentId = segmentParameter?.AsElementId();
                if (segmentId == null || segmentId == ElementId.InvalidElementId ||
                    diameterParameter == null)
                {
                    continue;
                }

                double nominalDiameter = diameterParameter.AsDouble();
                if (!IsFinitePositive(nominalDiameter))
                {
                    continue;
                }

                long key = GetIdValue(segmentId);
                List<PipeUsage> usages;
                if (!result.TryGetValue(key, out usages))
                {
                    usages = new List<PipeUsage>();
                    result[key] = usages;
                }

                usages.Add(new PipeUsage
                {
                    PipeId = pipe.Id,
                    NominalDiameter = nominalDiameter
                });
            }

            return result;
        }

        private static int CountRoutingPreferenceRules(Document document, ElementId segmentId)
        {
            int count = 0;
            foreach (PipeType pipeType in new FilteredElementCollector(document)
                         .OfClass(typeof(PipeType))
                         .Cast<PipeType>())
            {
                RoutingPreferenceManager manager = pipeType.RoutingPreferenceManager;
                if (manager == null || !manager.IsValidObject)
                {
                    continue;
                }

                count += GetRoutingRuleIndexes(manager, segmentId).Count;
            }

            return count;
        }

        private static List<int> GetRoutingRuleIndexes(
            RoutingPreferenceManager manager,
            ElementId segmentId)
        {
            List<int> indexes = new List<int>();
            int ruleCount = manager.GetNumberOfRules(RoutingPreferenceRuleGroupType.Segments);
            for (int i = 0; i < ruleCount; i++)
            {
                RoutingPreferenceRule rule =
                    manager.GetRule(RoutingPreferenceRuleGroupType.Segments, i);
                if (rule != null && rule.MEPPartId == segmentId)
                {
                    indexes.Add(i);
                }
            }

            return indexes;
        }

        private static List<SortamentWorksharingBlocker> GetWorksharingBlockers(
            Document document,
            PipeSegment segment,
            List<PipeUsage> pipeUsages)
        {
            List<SortamentWorksharingBlocker> blockers =
                new List<SortamentWorksharingBlocker>();

            if (!document.IsWorkshared)
            {
                return blockers;
            }

            HashSet<long> seen = new HashSet<long>();
            AddWorksharingBlocker(
                document,
                segment.Id,
                "segment",
                segment.Name,
                blockers,
                seen);

            foreach (PipeUsage usage in pipeUsages)
            {
                Pipe pipe = document.GetElement(usage.PipeId) as Pipe;
                AddWorksharingBlocker(
                    document,
                    usage.PipeId,
                    "pipe",
                    pipe?.Name ?? "Труба",
                    blockers,
                    seen);
            }

            foreach (PipeType pipeType in new FilteredElementCollector(document)
                         .OfClass(typeof(PipeType))
                         .Cast<PipeType>())
            {
                RoutingPreferenceManager manager = pipeType.RoutingPreferenceManager;
                if (manager == null || !manager.IsValidObject)
                {
                    continue;
                }

                if (GetRoutingRuleIndexes(manager, segment.Id).Count > 0)
                {
                    AddWorksharingBlocker(
                        document,
                        pipeType.Id,
                        "pipeType",
                        pipeType.Name,
                        blockers,
                        seen);
                }
            }

            return blockers;
        }

        private static void AddWorksharingBlocker(
            Document document,
            ElementId elementId,
            string kind,
            string name,
            List<SortamentWorksharingBlocker> blockers,
            HashSet<long> seen)
        {
            if (elementId == null || elementId == ElementId.InvalidElementId)
            {
                return;
            }

            long id = GetIdValue(elementId);
            if (!seen.Add(id))
            {
                return;
            }

            try
            {
                string owner;
                CheckoutStatus checkoutStatus =
                    WorksharingUtils.GetCheckoutStatus(document, elementId, out owner);
                if (checkoutStatus == CheckoutStatus.OwnedByOtherUser)
                {
                    blockers.Add(new SortamentWorksharingBlocker
                    {
                        ElementId = id,
                        Kind = kind,
                        Name = name,
                        Owner = string.IsNullOrWhiteSpace(owner) ? "неизвестно" : owner,
                        Reason = "занят другим пользователем"
                    });
                    return;
                }

                ModelUpdatesStatus updatesStatus =
                    WorksharingUtils.GetModelUpdatesStatus(document, elementId);
                if (updatesStatus == ModelUpdatesStatus.UpdatedInCentral)
                {
                    blockers.Add(new SortamentWorksharingBlocker
                    {
                        ElementId = id,
                        Kind = kind,
                        Name = name,
                        Owner = string.IsNullOrWhiteSpace(owner) ? "неизвестно" : owner,
                        Reason = "изменён в центральной модели (нужен Reload Latest)"
                    });
                }
                else if (updatesStatus == ModelUpdatesStatus.DeletedInCentral)
                {
                    blockers.Add(new SortamentWorksharingBlocker
                    {
                        ElementId = id,
                        Kind = kind,
                        Name = name,
                        Owner = string.IsNullOrWhiteSpace(owner) ? "неизвестно" : owner,
                        Reason = "удалён в центральной модели"
                    });
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Сортаменты: не удалось проверить worksharing: " + ex.Message);
            }
        }

        private static string BuildBlockersMessage(
            List<SortamentWorksharingBlocker> blockers)
        {
            string list = string.Join(
                "; ",
                blockers
                    .Take(5)
                    .Select(blocker =>
                        GetBlockerKindName(blocker.Kind) + " «" + blocker.Name + "» — " +
                        blocker.Reason +
                        (string.IsNullOrWhiteSpace(blocker.Owner)
                            ? string.Empty
                            : " (" + blocker.Owner + ")")));

            return "Применение невозможно: " + list +
                   (blockers.Count > 5 ? "; и ещё " + (blockers.Count - 5) + "." : ".");
        }

        private static string GetBlockerKindName(string kind)
        {
            switch (kind)
            {
                case "segment":
                    return "сегмент";
                case "pipe":
                    return "труба";
                case "pipeType":
                    return "тип трубы";
                default:
                    return string.IsNullOrWhiteSpace(kind) ? "элемент" : kind;
            }
        }

        private static string ComputeCatalogHash(PipeSegment segment)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("pipe-segment-v1|");
            builder.Append(GetIdValue(segment.Id).ToString(CultureInfo.InvariantCulture)).Append('|');
            builder.Append(segment.Name ?? string.Empty).Append('|');
            builder.Append(GetIdValue(segment.MaterialId).ToString(CultureInfo.InvariantCulture)).Append('|');
            builder.Append(GetIdValue(segment.ScheduleTypeId).ToString(CultureInfo.InvariantCulture)).Append('|');
            builder.Append(segment.Roughness.ToString("G17", CultureInfo.InvariantCulture)).Append('|');
            builder.Append(segment.Description ?? string.Empty).Append('|');

            foreach (SizeSnapshot size in GetSizeSnapshots(segment))
            {
                builder
                    .Append(size.NominalDiameter.ToString("G17", CultureInfo.InvariantCulture)).Append(':')
                    .Append(size.OuterDiameter.ToString("G17", CultureInfo.InvariantCulture)).Append(':')
                    .Append(size.InnerDiameter.ToString("G17", CultureInfo.InvariantCulture)).Append(':')
                    .Append(size.UsedInSizeLists ? '1' : '0')
                    .Append(size.UsedInSizing ? '1' : '0')
                    .Append(';');
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));
                StringBuilder result = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash)
                {
                    result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                }

                return result.ToString();
            }
        }

        private static int CountSizeMismatches(
            List<SizeSnapshot> actualSizes,
            List<SizeSnapshot> expectedSizes)
        {
            int mismatches = 0;
            foreach (SizeSnapshot expected in expectedSizes)
            {
                SizeSnapshot actual = FindSize(actualSizes, expected.NominalDiameter);
                if (actual == null || !IsSameSize(expected, actual))
                {
                    mismatches++;
                }
            }

            foreach (SizeSnapshot actual in actualSizes)
            {
                if (FindSize(expectedSizes, actual.NominalDiameter) == null)
                {
                    mismatches++;
                }
            }

            return mismatches;
        }

        private static SizeSnapshot FindSize(
            IEnumerable<SizeSnapshot> sizes,
            double nominalDiameter)
        {
            return sizes.FirstOrDefault(size =>
                IsNearlyEqual(size.NominalDiameter, nominalDiameter));
        }

        private static bool IsSameSize(SizeSnapshot first, SizeSnapshot second)
        {
            return IsNearlyEqual(first.NominalDiameter, second.NominalDiameter) &&
                   IsNearlyEqual(first.OuterDiameter, second.OuterDiameter) &&
                   IsNearlyEqual(first.InnerDiameter, second.InnerDiameter) &&
                   first.UsedInSizeLists == second.UsedInSizeLists &&
                   first.UsedInSizing == second.UsedInSizing;
        }

        private static bool IsNearlyEqual(double first, double second)
        {
            return Math.Abs(first - second) <= Tolerance;
        }

        private static bool IsFinitePositive(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;
        }

        private static MEPSize CreateMepSize(SizeSnapshot size)
        {
            return new MEPSize(
                size.NominalDiameter,
                size.InnerDiameter,
                size.OuterDiameter,
                size.UsedInSizeLists,
                size.UsedInSizing);
        }

        private static PipeSegment GetSegment(Document document, long segmentId)
        {
            PipeSegment segment = document.GetElement(ElementIdAdapter.FromValue(segmentId)) as PipeSegment;
            if (segment == null || !segment.IsValidObject)
            {
                throw new SortamentException("Выбранный PipeSegment не найден в документе.");
            }

            return segment;
        }

        private static bool IsUsableElementId(ElementId id)
        {
            return id != null && id != ElementId.InvalidElementId;
        }

        private static bool AreSameElementId(ElementId first, ElementId second)
        {
            if (first == null || second == null)
            {
                return first == null && second == null;
            }

            return first == second;
        }

        private static long GetIdValue(ElementId id)
        {
            return ElementIdAdapter.GetValue(id);
        }

        private static string GetSegmentBaseName(Document document, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "PipeSegment";
            }

            string trimmed = name.Trim();
            int end = trimmed.Length;
            while (end > 0 && char.IsDigit(trimmed[end - 1]))
            {
                end--;
            }

            if (end == 0 || end == trimmed.Length)
            {
                return trimmed;
            }

            string baseName = trimmed.Substring(0, end);
            bool hasNumberedRelative = new FilteredElementCollector(document)
                .OfClass(typeof(PipeSegment))
                .Cast<Element>()
                .Where(element => !string.Equals(
                    element.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                .Any(element => HasNumericSuffix(element.Name, baseName));

            return trimmed.Length - end == 1 || hasNumberedRelative
                ? baseName
                : trimmed;
        }

        private static bool HasNumericSuffix(string value, string baseName)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                string.IsNullOrWhiteSpace(baseName) ||
                value.Length <= baseName.Length ||
                !value.StartsWith(baseName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            for (int i = baseName.Length; i < value.Length; i++)
            {
                if (!char.IsDigit(value[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetNextNumberedName(
            Document document,
            Type elementType,
            string baseName)
        {
            HashSet<string> existingNames = new HashSet<string>(
                new FilteredElementCollector(document)
                    .OfClass(elementType)
                    .Cast<Element>()
                    .Select(element => element.Name),
                StringComparer.OrdinalIgnoreCase);

            string safeBaseName = string.IsNullOrWhiteSpace(baseName)
                ? "PipeSegment"
                : baseName.Trim();

            for (int number = 1; number < int.MaxValue; number++)
            {
                string candidate = safeBaseName + number;
                if (!existingNames.Contains(candidate))
                {
                    return candidate;
                }
            }

            throw new SortamentException("Не удалось сгенерировать уникальное имя.");
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static bool TryRollback(TransactionGroup group)
        {
            try
            {
                if (!group.HasStarted() || group.HasEnded())
                {
                    return false;
                }

                return group.RollBack() == TransactionStatus.RolledBack;
            }
            catch (Exception ex)
            {
                Logger.Error("Сортаменты: откат TransactionGroup не удался: " + ex);
                return false;
            }
        }

        private static void MergeResult(
            SortamentApplyResult target,
            SortamentResult source)
        {
            target.ProcessedSegmentCount++;
            target.AddedSizeCount += source.AddedSizeCount;
            target.UpdatedSizeCount += source.UpdatedSizeCount;
            target.RemovedSizeCount += source.RemovedSizeCount;
            target.MigratedPipeCount += source.MigratedPipeCount;
            target.UpdatedRoutingPreferenceCount += source.UpdatedRoutingPreferenceCount;
            target.Segments.Add(source);
            target.Details.Add(
                "Сегмент: " + source.OriginalSegmentName + " -> " + source.FinalSegmentName);
            target.Details.AddRange(source.Details);
            target.Warnings.AddRange(source.Warnings);
        }

        private sealed class SizeSnapshot
        {
            public double NominalDiameter { get; set; }

            public double OuterDiameter { get; set; }

            public double InnerDiameter { get; set; }

            public double WallThickness { get; set; }

            public bool UsedInSizeLists { get; set; }

            public bool UsedInSizing { get; set; }
        }

        private sealed class PipeUsage
        {
            public ElementId PipeId { get; set; }

            public double NominalDiameter { get; set; }
        }

        private sealed class UseDestinationTypesHandler : IDuplicateTypeNamesHandler
        {
            public DuplicateTypeAction OnDuplicateTypeNamesFound(
                DuplicateTypeNamesHandlerArgs args)
            {
                return DuplicateTypeAction.UseDestinationTypes;
            }
        }
    }

    internal static class ElementIdAdapter
    {
        public static long GetValue(ElementId id)
        {
            if (id == null || id == ElementId.InvalidElementId)
            {
                return 0;
            }

#if REVIT2024_OR_GREATER
            return id.Value;
#else
#pragma warning disable CS0618
            return id.IntegerValue;
#pragma warning restore CS0618
#endif
        }

        public static ElementId FromValue(long id)
        {
#if REVIT2024_OR_GREATER
            return new ElementId(id);
#else
            return new ElementId((int)id);
#endif
        }
    }
}
