using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using RevMate.Core.SystemSchemes;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Чтение инженерных систем и создание 3D-схем с параметром проекта и фильтрами.
    /// Сервис не зависит от UI.
    /// </summary>
    public sealed class SystemSchemeService
    {
        public const string ParameterName = "RevMate_ИмяСистемы";

        private static readonly Guid ParameterGuid =
            new Guid("0514c1b9-a4cf-4a90-a73d-b619f6bb80c3");

        private const string TransactionGroupName = "RevMate: схемы систем";
        private const string TransactionName = "Схемы систем";
        private const string TokenDelimiter = "|";

        public IReadOnlyList<MepSystemInfo> LoadSystems(Document document)
        {
            RequireDocument(document);
            return CollectSystemEntries(document)
                .Select(entry => new MepSystemInfo
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    TypeName = entry.TypeName,
                    Kind = entry.Kind,
                    ElementCount = entry.ElementCount
                })
                .ToList();
        }

        public IReadOnlyList<View3DInfo> LoadThreeDViews(Document document)
        {
            RequireDocument(document);

            List<View3DInfo> result = new List<View3DInfo>();
            foreach (View3D view in new FilteredElementCollector(document)
                         .OfClass(typeof(View3D))
                         .Cast<View3D>())
            {
                if (view == null || view.IsTemplate)
                {
                    continue;
                }

                result.Add(new View3DInfo
                {
                    Id = RevitId.ToLong(view.Id),
                    Name = view.Name
                });
            }

            result.Sort((left, right) =>
                string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        public ParameterStatusInfo GetParameterStatus(Document document)
        {
            RequireDocument(document);

            List<BindingInfo> bindings = ScanParameterBindings(document);
            BindingInfo own = bindings.FirstOrDefault(item => item.IsOwn);
            bool nameConflict = bindings.Any(item => item.IsNameMatch && !item.IsOwn);

            if (own != null)
            {
                if (!(own.Binding is InstanceBinding))
                {
                    return new ParameterStatusInfo
                    {
                        State = ParameterState.Conflict,
                        Message = "Параметр «" + ParameterName + "» уже есть в проекте, но имеет неподходящий тип привязки."
                    };
                }

                return new ParameterStatusInfo
                {
                    State = ParameterState.Exists,
                    Message = "Параметр уже есть в проекте — значения будут обновлены."
                };
            }

            if (nameConflict)
            {
                return new ParameterStatusInfo
                {
                    State = ParameterState.Conflict,
                    Message = "В проекте уже есть параметр «" + ParameterName +
                              "» с другим определением. Переименуйте или удалите его."
                };
            }

            return new ParameterStatusInfo
            {
                State = ParameterState.WillCreate,
                Message = "Параметр будет создан автоматически при первом создании схем."
            };
        }

        public SystemSchemeReport CreateSchemes(Document document, SystemSchemeOptions options)
        {
            RequireDocument(document);

            if (options == null)
            {
                throw new SystemSchemeException("Не переданы параметры создания схем.");
            }

            if (document.IsReadOnly)
            {
                throw new SystemSchemeException(
                    "Документ открыт только для чтения: создание схем невозможно.");
            }

            if (options.SelectedSystemIds == null || options.SelectedSystemIds.Count == 0)
            {
                throw new SystemSchemeException("Выберите хотя бы одну инженерную систему.");
            }

            ParameterStatusInfo parameterStatus = GetParameterStatus(document);
            if (parameterStatus.IsConflict)
            {
                throw new SystemSchemeException(parameterStatus.Message);
            }

            MembershipData membership = BuildMembership(document, parameterStatus.State == ParameterState.Exists);
            Dictionary<long, SystemEntry> entriesById = membership.Systems
                .ToDictionary(entry => entry.Id);

            List<SystemEntry> selectedSystems = new List<SystemEntry>();
            foreach (long systemId in options.SelectedSystemIds.Distinct())
            {
                SystemEntry entry;
                if (entriesById.TryGetValue(systemId, out entry))
                {
                    selectedSystems.Add(entry);
                }
            }

            if (selectedSystems.Count == 0)
            {
                throw new SystemSchemeException(
                    "Выбранные системы не найдены в модели. Обновите список систем.");
            }

            SystemSchemeReport report = new SystemSchemeReport
            {
                ParameterName = ParameterName,
                ParameterCreated = parameterStatus.State == ParameterState.WillCreate
            };

            if (selectedSystems.Count != options.SelectedSystemIds.Distinct().Count())
            {
                report.Warnings.Add("Часть выбранных систем не найдена в модели и пропущена.");
            }

            List<SchemeTarget> targets = BuildTargets(document, options, selectedSystems, report);
            if (targets.Count == 0 && report.SkippedViewNames.Count == 0)
            {
                throw new SystemSchemeException("Не удалось определить имена создаваемых схем.");
            }

            View3D baseView = null;
            if (options.BaseViewId >= 0)
            {
                baseView = document.GetElement(RevitId.FromLong(options.BaseViewId)) as View3D;
                if (baseView == null || baseView.IsTemplate)
                {
                    throw new SystemSchemeException("Образец 3D-вида не найден в документе.");
                }
            }

            bool baseHasTemplate = baseView != null &&
                                   baseView.ViewTemplateId != null &&
                                   baseView.ViewTemplateId != ElementId.InvalidElementId;

            using (TransactionGroup group = new TransactionGroup(document, TransactionGroupName))
            {
                try
                {
                    if (group.Start() != TransactionStatus.Started)
                    {
                        throw new SystemSchemeException(
                            "Не удалось начать группу транзакций для создания схем.");
                    }

                    using (Transaction transaction = new Transaction(document, TransactionName))
                    {
                        if (transaction.Start() != TransactionStatus.Started)
                        {
                            throw new SystemSchemeException(
                                "Не удалось начать транзакцию создания схем.");
                        }

                        Definition parameterDefinition;
                        bool parameterCreated = EnsureParameter(
                            document,
                            membership,
                            out parameterDefinition);
                        report.ParameterCreated = parameterCreated;

                        document.Regenerate();

                        Parameter sampleParameter = FindParameterSample(document, membership);
                        if (sampleParameter == null)
                        {
                            throw new SystemSchemeException(
                                "Не удалось получить доступ к параметру «" + ParameterName +
                                "» после его привязки к категориям.");
                        }

                        ElementId parameterId = sampleParameter.Id;
                        WriteParameterValues(document, membership, report);

                        if (targets.Count > 0)
                        {
                            List<ElementId> filterCategoryIds = GetFilterableCategories(
                                document,
                                membership.CategoryIds,
                                parameterId);
                            if (filterCategoryIds.Count == 0)
                            {
                                throw new SystemSchemeException(
                                    "Параметр «" + ParameterName +
                                    "» нельзя применить для фильтрации инженерных категорий модели.");
                            }

                            if (baseHasTemplate)
                            {
                                report.Warnings.Add(
                                    "Образец 3D-вида использует шаблон вида; копии отвязаны от шаблона, чтобы применить фильтры.");
                            }

                            ViewFamilyType defaultViewType = baseView == null
                                ? FindThreeDViewFamilyType(document)
                                : null;
                            if (baseView == null && defaultViewType == null)
                            {
                                throw new SystemSchemeException(
                                    "В проекте не найден тип 3D-вида для создания схемы.");
                            }

                            HashSet<string> filterNames = CollectFilterNames(document);
                            foreach (SchemeTarget target in targets)
                            {
                                View3D view = CreateView(
                                    document,
                                    baseView,
                                    defaultViewType,
                                    target.ViewName,
                                    baseHasTemplate);

                                ParameterFilterElement filter = CreateFilter(
                                    document,
                                    target,
                                    filterCategoryIds,
                                    parameterId,
                                    filterNames);

                                view.AddFilter(filter.Id);
                                view.SetFilterVisibility(filter.Id, false);

                                if (options.LockViews && !view.IsLocked)
                                {
                                    try
                                    {
                                        view.SaveOrientationAndLock();
                                    }
                                    catch (Exception ex)
                                    {
                                        report.Warnings.Add(
                                            "Не удалось заблокировать вид «" + target.ViewName +
                                            "»: " + ex.Message);
                                    }
                                }

                                report.CreatedViewNames.Add(target.ViewName);
                                report.CreatedFilterCount++;
                                if (report.FirstCreatedViewId <= 0)
                                {
                                    report.FirstCreatedViewId = RevitId.ToLong(view.Id);
                                }
                            }
                        }

                        if (transaction.Commit() != TransactionStatus.Committed)
                        {
                            throw new SystemSchemeException(
                                "Revit не принял изменения при создании схем. Изменения отменены.");
                        }
                    }

                    if (group.Assimilate() != TransactionStatus.Committed)
                    {
                        throw new SystemSchemeException(
                            "Не удалось объединить изменения в одну операцию отмены.");
                    }
                }
                catch (SystemSchemeException)
                {
                    RollbackGroup(group);
                    throw;
                }
                catch (Exception ex)
                {
                    RollbackGroup(group);
                    throw new SystemSchemeException(
                        "Не удалось создать схемы систем: " + ex.Message,
                        ex);
                }
            }

            return report;
        }

        private static void RequireDocument(Document document)
        {
            if (document == null)
            {
                throw new SystemSchemeException("Не открыт документ Revit.");
            }
        }

        private static void RollbackGroup(TransactionGroup group)
        {
            try
            {
                if (group != null && group.HasStarted() && !group.HasEnded())
                {
                    group.RollBack();
                }
            }
            catch (Exception)
            {
                // Откат уже мог произойти автоматически.
            }
        }

        private static List<SystemEntry> CollectSystemEntries(Document document)
        {
            List<SystemEntry> entries = new List<SystemEntry>();

            foreach (MEPSystem system in new FilteredElementCollector(document)
                         .OfClass(typeof(MEPSystem))
                         .Cast<MEPSystem>())
            {
                if (system == null || !system.IsValidObject)
                {
                    continue;
                }

                string name = (system.Name ?? string.Empty).Trim();
                if (name.Length == 0)
                {
                    continue;
                }

                int elementCount = CollectDirectElementIds(system).Count;
                if (elementCount == 0)
                {
                    continue;
                }

                entries.Add(new SystemEntry
                {
                    Id = RevitId.ToLong(system.Id),
                    Name = name,
                    TypeName = GetSystemTypeName(document, system),
                    Kind = GetSystemKind(system),
                    ElementCount = elementCount,
                    System = system
                });
            }

            AssignTokens(entries);
            entries.Sort((left, right) =>
            {
                int byName = string.Compare(
                    left.Name,
                    right.Name,
                    StringComparison.CurrentCultureIgnoreCase);
                if (byName != 0)
                {
                    return byName;
                }

                int byKind = string.Compare(
                    left.Kind,
                    right.Kind,
                    StringComparison.CurrentCultureIgnoreCase);
                return byKind != 0
                    ? byKind
                    : string.Compare(
                        left.TypeName ?? string.Empty,
                        right.TypeName ?? string.Empty,
                        StringComparison.CurrentCultureIgnoreCase);
            });

            return entries;
        }

        private static string GetSystemTypeName(Document document, MEPSystem system)
        {
            try
            {
                Element type = document.GetElement(system.GetTypeId());
                return type?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string GetSystemKind(MEPSystem system)
        {
            if (system is PipingSystem)
            {
                return "Трубопровод";
            }

            if (system is MechanicalSystem)
            {
                return "Воздуховод";
            }

            if (system is ElectricalSystem)
            {
                return "Электрика";
            }

            return "Система";
        }

        private static HashSet<long> CollectDirectElementIds(MEPSystem system)
        {
            HashSet<long> ids = new HashSet<long>();
            if (system == null)
            {
                return ids;
            }

            try
            {
                if (system.Elements != null)
                {
                    foreach (Element element in system.Elements)
                    {
                        if (element != null)
                        {
                            ids.Add(RevitId.ToLong(element.Id));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Некоторые системные элементы могут быть недоступны.
            }

            try
            {
                FamilyInstance baseEquipment = system.BaseEquipment;
                if (baseEquipment != null)
                {
                    ids.Add(RevitId.ToLong(baseEquipment.Id));
                }
            }
            catch (Exception)
            {
                // Базовое оборудование необязательно.
            }

            try
            {
                ConnectorManager manager = system.ConnectorManager;
                if (manager != null)
                {
                    foreach (Connector connector in manager.Connectors)
                    {
                        if (connector?.Owner != null)
                        {
                            ids.Add(RevitId.ToLong(connector.Owner.Id));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // У некоторых систем нет менеджера соединителей.
            }

            return ids;
        }

        private static void AssignTokens(List<SystemEntry> entries)
        {
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, SystemEntry> group in entries.GroupBy(
                         entry => entry.Name,
                         StringComparer.OrdinalIgnoreCase))
            {
                List<SystemEntry> items = group.ToList();
                foreach (SystemEntry entry in items)
                {
                    string candidate = entry.Name;
                    if (items.Count > 1)
                    {
                        string suffix = entry.Kind;
                        if (!string.IsNullOrWhiteSpace(entry.TypeName))
                        {
                            suffix += ", " + entry.TypeName;
                        }

                        candidate = entry.Name + " (" + suffix + ")";
                    }

                    candidate = SanitizeToken(candidate);
                    if (candidate.Length == 0)
                    {
                        candidate = "Система " + entry.Id;
                    }

                    string token = candidate;
                    int index = 2;
                    while (!used.Add(token))
                    {
                        token = candidate + " #" + index;
                        index++;
                    }

                    entry.Token = token;
                }
            }
        }

        private static string SanitizeToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return value.Replace(TokenDelimiter, "/").Trim();
        }

        private static MembershipData BuildMembership(Document document, bool readExistingValues)
        {
            MembershipData data = new MembershipData();
            List<SystemEntry> entries = CollectSystemEntries(document);
            data.Systems.AddRange(entries);

            Dictionary<string, List<SystemEntry>> byName =
                entries.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group => group.ToList(),
                        StringComparer.OrdinalIgnoreCase);

            Dictionary<long, HashSet<string>> map =
                new Dictionary<long, HashSet<string>>();

            foreach (SystemEntry entry in entries)
            {
                foreach (long elementId in CollectDirectElementIds(entry.System))
                {
                    AddToken(map, elementId, entry.Token);
                }
            }

            bool hasOurParameter = readExistingValues && FindOwnDefinition(document) != null;
            foreach (Element element in new FilteredElementCollector(document)
                         .WhereElementIsNotElementType())
            {
                if (element == null)
                {
                    continue;
                }

                long elementId = RevitId.ToLong(element.Id);
                string rawSystemName = null;
                try
                {
                    Parameter systemNameParameter =
                        element.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
                    rawSystemName = systemNameParameter?.AsString();
                }
                catch (Exception)
                {
                    // Не у всех элементов есть системный параметр.
                }

                if (!string.IsNullOrWhiteSpace(rawSystemName))
                {
                    foreach (SystemEntry entry in MatchSystems(rawSystemName, byName))
                    {
                        AddToken(map, elementId, entry.Token);
                    }
                }

                if (hasOurParameter)
                {
                    Parameter ownParameter = FindOwnParameter(element);
                    if (ownParameter != null && !string.IsNullOrEmpty(ownParameter.AsString()))
                    {
                        data.ExistingValueElementIds.Add(elementId);
                    }
                }
            }

            ExpandNestedSharedFamilies(document, map);
            data.ElementTokens = map;
            data.CategoryIds = CollectCategories(document, map);

            return data;
        }

        private static IEnumerable<SystemEntry> MatchSystems(
            string rawValue,
            Dictionary<string, List<SystemEntry>> byName)
        {
            string trimmed = rawValue.Trim();
            List<SystemEntry> matches;
            if (byName.TryGetValue(trimmed, out matches))
            {
                foreach (SystemEntry entry in matches)
                {
                    yield return entry;
                }

                yield break;
            }

            foreach (string part in trimmed.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim();
                if (name.Length == 0 || !byName.TryGetValue(name, out matches))
                {
                    continue;
                }

                foreach (SystemEntry entry in matches)
                {
                    yield return entry;
                }
            }
        }

        private static void AddToken(
            Dictionary<long, HashSet<string>> map,
            long elementId,
            string token)
        {
            if (elementId <= 0 || string.IsNullOrEmpty(token))
            {
                return;
            }

            HashSet<string> tokens;
            if (!map.TryGetValue(elementId, out tokens))
            {
                tokens = new HashSet<string>(StringComparer.Ordinal);
                map[elementId] = tokens;
            }

            tokens.Add(token);
        }

        private static void ExpandNestedSharedFamilies(
            Document document,
            Dictionary<long, HashSet<string>> map)
        {
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (long elementId in map.Keys.ToList())
                {
                    Element element = document.GetElement(RevitId.FromLong(elementId));
                    FamilyInstance instance = element as FamilyInstance;
                    if (instance == null)
                    {
                        continue;
                    }

                    ICollection<ElementId> subComponentIds;
                    try
                    {
                        subComponentIds = instance.GetSubComponentIds();
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (subComponentIds == null || subComponentIds.Count == 0)
                    {
                        continue;
                    }

                    List<string> parentTokens = map[elementId].ToList();
                    foreach (ElementId subComponentId in subComponentIds)
                    {
                        if (subComponentId == null || subComponentId == ElementId.InvalidElementId)
                        {
                            continue;
                        }

                        long childId = RevitId.ToLong(subComponentId);
                        if (childId == elementId)
                        {
                            continue;
                        }

                        Element child = document.GetElement(subComponentId);
                        if (child == null)
                        {
                            continue;
                        }

                        HashSet<string> childTokens;
                        if (!map.TryGetValue(childId, out childTokens))
                        {
                            childTokens = new HashSet<string>(StringComparer.Ordinal);
                            map[childId] = childTokens;
                        }

                        foreach (string token in parentTokens)
                        {
                            if (childTokens.Add(token))
                            {
                                changed = true;
                            }
                        }
                    }
                }
            }
        }

        private static readonly BuiltInCategory[] EngineeringCategories =
        {
            BuiltInCategory.OST_PipeCurves,
            BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory,
            BuiltInCategory.OST_FlexPipeCurves,
            BuiltInCategory.OST_PipeInsulations,
            BuiltInCategory.OST_DuctCurves,
            BuiltInCategory.OST_DuctFitting,
            BuiltInCategory.OST_DuctAccessory,
            BuiltInCategory.OST_FlexDuctCurves,
            BuiltInCategory.OST_DuctInsulations,
            BuiltInCategory.OST_DuctLinings,
            BuiltInCategory.OST_DuctTerminal,
            BuiltInCategory.OST_MechanicalEquipment,
            BuiltInCategory.OST_PlumbingFixtures,
            BuiltInCategory.OST_Sprinklers,
            BuiltInCategory.OST_ElectricalEquipment,
            BuiltInCategory.OST_ElectricalFixtures,
            BuiltInCategory.OST_LightingFixtures,
            BuiltInCategory.OST_LightingDevices,
            BuiltInCategory.OST_CableTray,
            BuiltInCategory.OST_CableTrayFitting,
            BuiltInCategory.OST_Conduit,
            BuiltInCategory.OST_ConduitFitting,
            BuiltInCategory.OST_CommunicationDevices,
            BuiltInCategory.OST_DataDevices,
            BuiltInCategory.OST_FireAlarmDevices,
            BuiltInCategory.OST_SecurityDevices,
            BuiltInCategory.OST_TelephoneDevices,
            BuiltInCategory.OST_Wire
        };

        private static List<ElementId> CollectCategories(
            Document document,
            Dictionary<long, HashSet<string>> map)
        {
            List<ElementId> categories = new List<ElementId>();
            HashSet<long> seen = new HashSet<long>();

            foreach (long elementId in map.Keys)
            {
                Element element = document.GetElement(RevitId.FromLong(elementId));
                AddCategory(element?.Category, categories, seen);
            }

            foreach (BuiltInCategory builtInCategory in EngineeringCategories)
            {
                AddCategory(
                    Category.GetCategory(document, builtInCategory),
                    categories,
                    seen);
            }

            return categories;
        }

        private static void AddCategory(
            Category category,
            List<ElementId> categories,
            HashSet<long> seen)
        {
            if (category == null || !category.AllowsBoundParameters)
            {
                return;
            }

            long categoryId = RevitId.ToLong(category.Id);
            if (seen.Add(categoryId))
            {
                categories.Add(category.Id);
            }
        }

        private static List<SchemeTarget> BuildTargets(
            Document document,
            SystemSchemeOptions options,
            List<SystemEntry> selectedSystems,
            SystemSchemeReport report)
        {
            List<SchemeTarget> targets = new List<SchemeTarget>();
            HashSet<string> existingViewNames = CollectViewNames(document);

            if (options.IsCombined)
            {
                string name = (options.CombinedName ?? string.Empty).Trim();
                if (name.Length == 0)
                {
                    throw new SystemSchemeException("Укажите имя общей схемы.");
                }

                if (existingViewNames.Contains(name))
                {
                    report.SkippedViewNames.Add(name);
                    return targets;
                }

                SchemeTarget target = new SchemeTarget
                {
                    ViewName = name
                };
                foreach (SystemEntry entry in selectedSystems)
                {
                    target.Tokens.Add(entry.Token);
                }

                targets.Add(target);
                return targets;
            }

            string prefix = (options.Prefix ?? string.Empty).Trim();
            HashSet<string> reserved = new HashSet<string>(
                existingViewNames,
                StringComparer.OrdinalIgnoreCase);

            foreach (SystemEntry entry in selectedSystems)
            {
                string name = prefix + entry.Name;
                if (reserved.Contains(name))
                {
                    report.SkippedViewNames.Add(name);
                    continue;
                }

                reserved.Add(name);
                SchemeTarget target = new SchemeTarget
                {
                    ViewName = name
                };
                target.Tokens.Add(entry.Token);
                targets.Add(target);
            }

            return targets;
        }

        private static HashSet<string> CollectViewNames(Document document)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (View view in new FilteredElementCollector(document)
                         .OfClass(typeof(View))
                         .Cast<View>())
            {
                if (view != null)
                {
                    names.Add(view.Name);
                }
            }

            return names;
        }

        private static HashSet<string> CollectFilterNames(Document document)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ParameterFilterElement filter in new FilteredElementCollector(document)
                         .OfClass(typeof(ParameterFilterElement))
                         .Cast<ParameterFilterElement>())
            {
                if (filter != null)
                {
                    names.Add(filter.Name);
                }
            }

            foreach (SelectionFilterElement filter in new FilteredElementCollector(document)
                         .OfClass(typeof(SelectionFilterElement))
                         .Cast<SelectionFilterElement>())
            {
                if (filter != null)
                {
                    names.Add(filter.Name);
                }
            }

            return names;
        }

        private static string GetUniqueName(string desiredName, HashSet<string> usedNames)
        {
            string name = desiredName;
            int index = 2;
            while (usedNames.Contains(name))
            {
                name = desiredName + "_" + index;
                index++;
            }

            usedNames.Add(name);
            return name;
        }

        private static List<BindingInfo> ScanParameterBindings(Document document)
        {
            List<BindingInfo> result = new List<BindingInfo>();
            DefinitionBindingMapIterator iterator = document.ParameterBindings.ForwardIterator();
            try
            {
                iterator.Reset();
                while (iterator.MoveNext())
                {
                    Definition definition = iterator.Key;
                    ElementBinding binding = iterator.Current as ElementBinding;
                    if (definition == null || binding == null)
                    {
                        continue;
                    }

                    bool hasGuid;
                    Guid guid;
                    TryGetSharedParameterGuid(document, definition, out hasGuid, out guid);
                    result.Add(new BindingInfo
                    {
                        Definition = definition,
                        Binding = binding,
                        IsOwn = hasGuid && guid == ParameterGuid,
                        IsNameMatch = string.Equals(
                            definition.Name,
                            ParameterName,
                            StringComparison.OrdinalIgnoreCase)
                    });
                }
            }
            finally
            {
                iterator.Dispose();
            }

            return result;
        }

        private static void TryGetSharedParameterGuid(
            Document document,
            Definition definition,
            out bool hasGuid,
            out Guid guid)
        {
            hasGuid = false;
            guid = Guid.Empty;

            InternalDefinition internalDefinition = definition as InternalDefinition;
            if (internalDefinition == null)
            {
                return;
            }

            SharedParameterElement sharedParameter =
                document.GetElement(internalDefinition.Id) as SharedParameterElement;
            if (sharedParameter == null)
            {
                return;
            }

            guid = sharedParameter.GuidValue;
            hasGuid = true;
        }

        private static Definition FindOwnDefinition(Document document)
        {
            BindingInfo own = ScanParameterBindings(document).FirstOrDefault(item => item.IsOwn);
            return own?.Definition;
        }

        private static bool EnsureParameter(
            Document document,
            MembershipData membership,
            out Definition definition)
        {
            List<BindingInfo> bindings = ScanParameterBindings(document);
            BindingInfo own = bindings.FirstOrDefault(item => item.IsOwn);
            bool nameConflict = bindings.Any(item => item.IsNameMatch && !item.IsOwn);

            if (nameConflict && own == null)
            {
                throw new SystemSchemeException(
                    "В проекте уже есть параметр «" + ParameterName +
                    "» с другим определением. Переименуйте или удалите его.");
            }

            if (own != null && !(own.Binding is InstanceBinding))
            {
                throw new SystemSchemeException(
                    "Параметр «" + ParameterName + "» уже есть в проекте, но имеет неподходящий тип привязки.");
            }

            List<ElementId> requiredCategories = membership.CategoryIds
                .GroupBy(id => RevitId.ToLong(id))
                .Select(group => group.First())
                .ToList();
            if (requiredCategories.Count == 0)
            {
                throw new SystemSchemeException(
                    "Не найдено инженерных категорий для привязки параметра.");
            }

            if (own == null)
            {
                definition = CreateSharedParameter(document, requiredCategories);
                return true;
            }

            definition = own.Definition;
            InstanceBinding existingBinding = (InstanceBinding)own.Binding;
            HashSet<long> existingCategoryIds = new HashSet<long>();
            List<Category> categoriesToBind = new List<Category>();
            if (existingBinding.Categories != null)
            {
                foreach (Category category in existingBinding.Categories)
                {
                    if (category != null && existingCategoryIds.Add(RevitId.ToLong(category.Id)))
                    {
                        categoriesToBind.Add(category);
                    }
                }
            }

            bool bindingChanged = false;
            foreach (ElementId categoryId in requiredCategories)
            {
                if (existingCategoryIds.Contains(RevitId.ToLong(categoryId)))
                {
                    continue;
                }

                Category category = Category.GetCategory(document, categoryId);
                if (category == null)
                {
                    continue;
                }

                categoriesToBind.Add(category);
                existingCategoryIds.Add(RevitId.ToLong(categoryId));
                bindingChanged = true;
            }

            if (bindingChanged)
            {
                CategorySet categorySet = new CategorySet();
                foreach (Category category in categoriesToBind)
                {
                    categorySet.Insert(category);
                }

                InstanceBinding newBinding = new InstanceBinding(categorySet);
                ReinsertBinding(document, definition, newBinding);
            }

            return false;
        }

        private static Definition CreateSharedParameter(
            Document document,
            List<ElementId> categoryIds)
        {
            Application application = document.Application;
            string originalSharedFile = application.SharedParametersFilename;
            string tempFile = Path.Combine(
                Path.GetTempPath(),
                "RevMate_SystemSchemes_" + Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                File.WriteAllText(tempFile, string.Empty);
                application.SharedParametersFilename = tempFile;

                DefinitionFile definitionFile = application.OpenSharedParameterFile();
                if (definitionFile == null)
                {
                    throw new SystemSchemeException(
                        "Не удалось открыть временный файл общих параметров.");
                }

                DefinitionGroup group = definitionFile.Groups.Create("RevMate");
#if REVIT2022_OR_GREATER
                ExternalDefinitionCreationOptions options =
                    new ExternalDefinitionCreationOptions(ParameterName, SpecTypeId.String.Text);
#else
                ExternalDefinitionCreationOptions options =
                    new ExternalDefinitionCreationOptions(ParameterName, ParameterType.Text);
#endif
                options.GUID = ParameterGuid;
                options.Description = "Имя инженерной системы для фильтров схем RevMate.";
                options.Visible = true;
                options.UserModifiable = true;
                options.HideWhenNoValue = false;

                Definition definition = group.Definitions.Create(options);
                if (definition == null)
                {
                    throw new SystemSchemeException(
                        "Не удалось создать определение параметра «" + ParameterName + "».");
                }

                CategorySet categorySet = new CategorySet();
                foreach (ElementId categoryId in categoryIds)
                {
                    Category category = Category.GetCategory(document, categoryId);
                    if (category != null)
                    {
                        categorySet.Insert(category);
                    }
                }

                InstanceBinding binding = new InstanceBinding(categorySet);
                bool inserted;
                try
                {
                    inserted = InsertBinding(document, definition, binding);
                }
                catch (Exception)
                {
                    inserted = false;
                }

                if (!inserted)
                {
                    try
                    {
                        inserted = ReinsertBinding(document, definition, binding);
                    }
                    catch (Exception)
                    {
                        inserted = false;
                    }
                }

                if (!inserted)
                {
                    throw new SystemSchemeException(
                        "Не удалось добавить параметр «" + ParameterName + "» в проект.");
                }

                return definition;
            }
            finally
            {
                try
                {
                    application.SharedParametersFilename = originalSharedFile ?? string.Empty;
                }
                catch (Exception)
                {
                    // Восстановление настройки не должно скрывать исходную ошибку.
                }

                try
                {
                    if (File.Exists(tempFile))
                    {
                        File.Delete(tempFile);
                    }
                }
                catch (Exception)
                {
                    // Временный файл может быть ещё занят Revit.
                }
            }
        }

        private static bool InsertBinding(
            Document document,
            Definition definition,
            InstanceBinding binding)
        {
#if REVIT2022_OR_GREATER
            return document.ParameterBindings.Insert(definition, binding, GroupTypeId.Text);
#else
            return document.ParameterBindings.Insert(definition, binding, BuiltInParameterGroup.PG_TEXT);
#endif
        }

        private static bool ReinsertBinding(
            Document document,
            Definition definition,
            InstanceBinding binding)
        {
#if REVIT2022_OR_GREATER
            return document.ParameterBindings.ReInsert(definition, binding, GroupTypeId.Text);
#else
            return document.ParameterBindings.ReInsert(definition, binding, BuiltInParameterGroup.PG_TEXT);
#endif
        }

        private static Parameter FindOwnParameter(Element element)
        {
            if (element == null)
            {
                return null;
            }

            try
            {
                return element.get_Parameter(ParameterGuid);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Parameter FindParameterSample(Document document, MembershipData membership)
        {
            foreach (long elementId in membership.ElementTokens.Keys)
            {
                Element element = document.GetElement(RevitId.FromLong(elementId));
                Parameter parameter = FindOwnParameter(element);
                if (parameter != null)
                {
                    return parameter;
                }
            }

            return null;
        }

        private static void WriteParameterValues(
            Document document,
            MembershipData membership,
            SystemSchemeReport report)
        {
            HashSet<long> elementIds = new HashSet<long>(membership.ElementTokens.Keys);
            elementIds.UnionWith(membership.ExistingValueElementIds);

            int updated = 0;
            int missingParameter = 0;
            int failed = 0;

            foreach (long elementId in elementIds)
            {
                Element element = document.GetElement(RevitId.FromLong(elementId));
                if (element == null)
                {
                    continue;
                }

                Parameter parameter = FindOwnParameter(element);
                if (parameter == null)
                {
                    missingParameter++;
                    continue;
                }

                HashSet<string> tokens;
                string desiredValue = membership.ElementTokens.TryGetValue(elementId, out tokens)
                    ? FormatTokens(tokens)
                    : string.Empty;
                string currentValue = parameter.AsString() ?? string.Empty;
                if (string.Equals(desiredValue, currentValue, StringComparison.Ordinal))
                {
                    continue;
                }

                if (parameter.IsReadOnly)
                {
                    failed++;
                    continue;
                }

                try
                {
                    if (parameter.Set(desiredValue))
                    {
                        updated++;
                    }
                    else
                    {
                        failed++;
                    }
                }
                catch (Exception)
                {
                    failed++;
                }
            }

            report.UpdatedElementCount = updated;
            if (missingParameter > 0)
            {
                report.Warnings.Add(
                    "Параметр не найден у " + missingParameter +
                    " элементов систем — они не будут учтены фильтрами.");
            }

            if (failed > 0)
            {
                report.Warnings.Add(
                    "Не удалось записать параметр для " + failed + " элементов.");
            }
        }

        private static string FormatTokens(IEnumerable<string> tokens)
        {
            IEnumerable<string> ordered = tokens
                .Where(token => !string.IsNullOrEmpty(token))
                .OrderBy(token => token, StringComparer.OrdinalIgnoreCase);
            return string.Concat(ordered.Select(token => TokenDelimiter + token + TokenDelimiter));
        }

        private static List<ElementId> GetFilterableCategories(
            Document document,
            List<ElementId> candidateCategories,
            ElementId parameterId)
        {
            List<ElementId> result = new List<ElementId>();
            long parameterIdValue = RevitId.ToLong(parameterId);

            foreach (ElementId categoryId in candidateCategories)
            {
                ICollection<ElementId> common = ParameterFilterUtilities.GetFilterableParametersInCommon(
                    document,
                    new List<ElementId> { categoryId });
                if (common != null &&
                    common.Any(id => RevitId.ToLong(id) == parameterIdValue))
                {
                    result.Add(categoryId);
                }
            }

            return result;
        }

        private static ViewFamilyType FindThreeDViewFamilyType(Document document)
        {
            foreach (ViewFamilyType type in new FilteredElementCollector(document)
                         .OfClass(typeof(ViewFamilyType))
                         .Cast<ViewFamilyType>())
            {
                if (type != null && type.ViewFamily == ViewFamily.ThreeDimensional)
                {
                    return type;
                }
            }

            return null;
        }

        private static View3D CreateView(
            Document document,
            View3D baseView,
            ViewFamilyType defaultViewType,
            string viewName,
            bool detachTemplate)
        {
            View3D view;
            if (baseView != null)
            {
                ElementId duplicateId = baseView.Duplicate(ViewDuplicateOption.Duplicate);
                view = document.GetElement(duplicateId) as View3D;
                if (view == null)
                {
                    throw new SystemSchemeException(
                        "Не удалось скопировать образец 3D-вида «" + baseView.Name + "».");
                }

                if (detachTemplate &&
                    view.ViewTemplateId != null &&
                    view.ViewTemplateId != ElementId.InvalidElementId)
                {
                    view.ViewTemplateId = ElementId.InvalidElementId;
                }
            }
            else
            {
                view = View3D.CreateIsometric(document, defaultViewType.Id);
                if (view == null)
                {
                    throw new SystemSchemeException("Не удалось создать 3D-вид.");
                }
            }

            try
            {
                view.Name = viewName;
            }
            catch (Exception ex)
            {
                throw new SystemSchemeException(
                    "Не удалось задать имя 3D-вида «" + viewName + "»: " + ex.Message,
                    ex);
            }

            return view;
        }

        private static ParameterFilterElement CreateFilter(
            Document document,
            SchemeTarget target,
            List<ElementId> categoryIds,
            ElementId parameterId,
            HashSet<string> usedFilterNames)
        {
            string filterName = GetUniqueName(target.ViewName, usedFilterNames);
            List<FilterRule> rules = new List<FilterRule>();
            foreach (string token in target.Tokens)
            {
                string wrappedToken = TokenDelimiter + token + TokenDelimiter;
#if REVIT2023_OR_GREATER
                rules.Add(ParameterFilterRuleFactory.CreateNotContainsRule(
                    parameterId,
                    wrappedToken));
#else
                rules.Add(ParameterFilterRuleFactory.CreateNotContainsRule(
                    parameterId,
                    wrappedToken,
                    true));
#endif
            }

            ElementParameterFilter elementFilter = new ElementParameterFilter(rules);
            return ParameterFilterElement.Create(
                document,
                filterName,
                categoryIds,
                elementFilter);
        }

        private sealed class BindingInfo
        {
            public Definition Definition { get; set; }

            public ElementBinding Binding { get; set; }

            public bool IsOwn { get; set; }

            public bool IsNameMatch { get; set; }
        }

        private sealed class SystemEntry
        {
            public long Id { get; set; }

            public string Name { get; set; }

            public string TypeName { get; set; }

            public string Kind { get; set; }

            public string Token { get; set; }

            public int ElementCount { get; set; }

            public MEPSystem System { get; set; }
        }

        private sealed class MembershipData
        {
            public MembershipData()
            {
                Systems = new List<SystemEntry>();
                ElementTokens = new Dictionary<long, HashSet<string>>();
                ExistingValueElementIds = new HashSet<long>();
                CategoryIds = new List<ElementId>();
            }

            public List<SystemEntry> Systems { get; private set; }

            public Dictionary<long, HashSet<string>> ElementTokens { get; set; }

            public HashSet<long> ExistingValueElementIds { get; private set; }

            public List<ElementId> CategoryIds { get; set; }
        }

        private sealed class SchemeTarget
        {
            public SchemeTarget()
            {
                Tokens = new List<string>();
            }

            public string ViewName { get; set; }

            public List<string> Tokens { get; private set; }
        }
    }
}
