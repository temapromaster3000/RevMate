using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using RevMate.Core.SystemSchemes;
using RevMate.Revit.Infrastructure;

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
            List<SystemEntry> entries = CollectSystemEntries(document);
            HashSet<long> createdSystemIds = FindCreatedSystemIds(document, entries);
            return entries
                .Select(entry => new MepSystemInfo
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    TypeName = entry.TypeName,
                    Kind = entry.Kind,
                    ElementCount = entry.ElementCount,
                    HasScheme = createdSystemIds.Contains(entry.Id)
                })
                .ToList();
        }

        public IReadOnlyList<SystemNetworkSuggestion> FindContinuationNetworks(
            Document document,
            SystemNetworkSearchOptions options)
        {
            RequireDocument(document);
            if (options == null)
            {
                options = new SystemNetworkSearchOptions();
            }

            if (!IsValidNetworkOptions(options))
            {
                throw new SystemSchemeException(
                    "Некорректные допуски поиска сетей: проверьте зазор, смещение и угол.");
            }

            List<SystemEntry> entries = CollectSystemEntries(document);
            HashSet<long> createdSystemIds = FindCreatedSystemIds(document, entries);
            if (createdSystemIds.Count > 0)
            {
                entries = entries
                    .Where(entry => !createdSystemIds.Contains(entry.Id))
                    .ToList();
            }

            if (entries.Count < 2)
            {
                return new List<SystemNetworkSuggestion>();
            }

            Dictionary<long, SystemEntry> entriesById = new Dictionary<long, SystemEntry>();
            Dictionary<long, string> systemKeys = new Dictionary<long, string>();
            Dictionary<long, HashSet<long>> elementSystems = new Dictionary<long, HashSet<long>>();
            Dictionary<long, HashSet<long>> equipmentBySystem = new Dictionary<long, HashSet<long>>();
            List<SystemNetworkSystem> nodes = new List<SystemNetworkSystem>();

            foreach (SystemEntry entry in entries)
            {
                entriesById[entry.Id] = entry;
                string systemKey = BuildSystemKey(entry);
                systemKeys[entry.Id] = systemKey;
                nodes.Add(new SystemNetworkSystem
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    Kind = entry.Kind,
                    SystemKey = systemKey
                });
            }

            Dictionary<long, List<Connector>> connectorsBySystem =
                CollectConnectorsBySystem(document, entries, entriesById);

            foreach (KeyValuePair<long, List<Connector>> pair in connectorsBySystem)
            {
                foreach (Connector connector in pair.Value)
                {
                    if (connector == null || connector.Owner == null)
                    {
                        continue;
                    }

                    long elementId = RevitId.ToLong(connector.Owner.Id);
                    if (elementId <= 0)
                    {
                        continue;
                    }

                    HashSet<long> owners;
                    if (!elementSystems.TryGetValue(elementId, out owners))
                    {
                        owners = new HashSet<long>();
                        elementSystems[elementId] = owners;
                    }

                    owners.Add(pair.Key);
                }
            }

            List<SystemContinuationEnd> openEnds = new List<SystemContinuationEnd>();
            List<SystemContinuationMatch> links = new List<SystemContinuationMatch>();
            HashSet<string> connectedPairs = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> seenConnectors = new HashSet<string>(StringComparer.Ordinal);

            foreach (SystemEntry entry in entries)
            {
                string systemKey = systemKeys[entry.Id];
                List<Connector> connectors;
                if (!connectorsBySystem.TryGetValue(entry.Id, out connectors))
                {
                    connectors = new List<Connector>();
                }

                foreach (Connector connector in connectors)
                {
                    if (connector == null)
                    {
                        continue;
                    }

                    long ownerId = 0;
                    int connectorId = 0;
                    Domain domain;
                    ConnectorProfileType shape;
                    ConnectorType connectorType;
                    bool isConnected;

                    try
                    {
                        ownerId = connector.Owner != null ? RevitId.ToLong(connector.Owner.Id) : 0;
                        connectorId = connector.Id;
                        domain = connector.Domain;
                        shape = connector.Shape;
                        connectorType = connector.ConnectorType;
                        isConnected = connector.IsConnected;
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (ownerId <= 0 || domain == Domain.DomainUndefined ||
                        connectorType == ConnectorType.Logical ||
                        !IsConnectorDomainForSystem(entry.System, domain))
                    {
                        continue;
                    }

                    string connectorKey =
                        ownerId.ToString(CultureInfo.InvariantCulture) + ":" +
                        connectorId.ToString(CultureInfo.InvariantCulture);
                    if (!seenConnectors.Add(entry.Id.ToString(CultureInfo.InvariantCulture) + ":" + connectorKey))
                    {
                        continue;
                    }

                    double size1;
                    double size2;
                    TryReadConnectorSize(connector, shape, out size1, out size2);

                    if (IsEquipmentElement(connector.Owner))
                    {
                        RecordEquipment(equipmentBySystem, entry.Id, ownerId);
                    }

                    CollectEquipmentLinks(connector, entry.Id, equipmentBySystem);

                    if (isConnected)
                    {
                        CollectConnectedLinks(
                            connector,
                            domain,
                            shape,
                            size1,
                            size2,
                            entry,
                            entriesById,
                            systemKeys,
                            elementSystems,
                            connectedPairs,
                            links);
                    }
                    else if (connectorType == ConnectorType.End)
                    {
                        SystemContinuationEnd openEnd = TryCreateOpenEnd(
                            connector,
                            entry.Id,
                            systemKey,
                            domain.ToString(),
                            shape.ToString(),
                            size1,
                            size2);
                        if (openEnd != null)
                        {
                            openEnds.Add(openEnd);
                        }
                    }
                }
            }

            foreach (SystemNetworkSystem node in nodes)
            {
                HashSet<long> equipment;
                if (equipmentBySystem.TryGetValue(node.Id, out equipment) && equipment.Count > 0)
                {
                    node.ConnectedEquipmentIds.AddRange(equipment);
                }
            }

            List<SystemContinuationMatch> gapLinks =
                SystemNetworkMatcher.FindGapLinks(openEnds, options);
            links.AddRange(gapLinks);

            List<SystemNetworkSuggestion> suggestions =
                SystemNetworkMatcher.BuildNetworks(nodes, links, openEnds, options);

            int twoPipeCount = suggestions.Count(item => item.IsTwoPipe);
            Logger.Info(
                "Схемы систем: поиск сетей — систем: " + entries.Count +
                ", открытых торцов: " + openEnds.Count +
                ", связей зазором: " + gapLinks.Count +
                ", связей соединением: " + (links.Count - gapLinks.Count) +
                ", найдено сетей: " + suggestions.Count +
                " (двухтрубных: " + twoPipeCount + ").");

            return suggestions;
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

        private static bool IsValidNetworkOptions(SystemNetworkSearchOptions options)
        {
            return IsFiniteNonNegative(options.MaxGapMm) &&
                   IsFiniteNonNegative(options.MaxOffsetMm) &&
                   IsFiniteNonNegative(options.MaxAngleDegrees) &&
                   options.MaxAngleDegrees < 90.0 &&
                   (!options.IncludeTwoPipe ||
                    IsFiniteNonNegative(options.MaxTwoPipeDistanceMm));
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private static string BuildSystemKey(SystemEntry entry)
        {
            long typeId = -1;
            try
            {
                typeId = RevitId.ToLong(entry.System.GetTypeId());
            }
            catch (Exception)
            {
                // Тип системы необязателен для ключа, используем имя типа.
            }

            string typeKey = typeId > 0
                ? typeId.ToString(CultureInfo.InvariantCulture)
                : (entry.TypeName ?? string.Empty);
            return (entry.Kind ?? string.Empty) + "|" + typeKey;
        }

        private static void AddElementConnectors(Element element, List<Connector> connectors)
        {
            if (element == null)
            {
                return;
            }

            MEPCurve curve = element as MEPCurve;
            if (curve != null)
            {
                try
                {
                    AddConnectors(curve.ConnectorManager, connectors);
                }
                catch (Exception)
                {
                    // У элемента может не быть доступного менеджера соединителей.
                }
            }

            FamilyInstance instance = element as FamilyInstance;
            if (instance != null)
            {
                try
                {
                    MEPModel mepModel = instance.MEPModel;
                    if (mepModel != null)
                    {
                        AddConnectors(mepModel.ConnectorManager, connectors);
                    }
                }
                catch (Exception)
                {
                    // У семейства может не быть MEP-модели.
                }
            }
        }

        private static void AddConnectors(ConnectorManager manager, List<Connector> connectors)
        {
            if (manager == null)
            {
                return;
            }

            ConnectorSet set = manager.Connectors;
            if (set == null)
            {
                return;
            }

            foreach (Connector connector in set)
            {
                if (connector != null)
                {
                    connectors.Add(connector);
                }
            }
        }

        private static void TryReadConnectorSize(
            Connector connector,
            ConnectorProfileType shape,
            out double size1,
            out double size2)
        {
            size1 = 0.0;
            size2 = 0.0;
            if (connector == null)
            {
                return;
            }

            try
            {
                if (shape == ConnectorProfileType.Round)
                {
                    size1 = UnitUtils.ConvertFromInternalUnits(
                        connector.Radius,
                        UnitTypeId.Millimeters) * 2.0;
                }
                else
                {
                    size1 = UnitUtils.ConvertFromInternalUnits(
                        connector.Width,
                        UnitTypeId.Millimeters);
                    size2 = UnitUtils.ConvertFromInternalUnits(
                        connector.Height,
                        UnitTypeId.Millimeters);
                }
            }
            catch (Exception)
            {
                // Размеры недоступны — оставляем нули.
            }

            if (double.IsNaN(size1) || double.IsInfinity(size1) || size1 < 0.0)
            {
                size1 = 0.0;
            }

            if (double.IsNaN(size2) || double.IsInfinity(size2) || size2 < 0.0)
            {
                size2 = 0.0;
            }
        }

        private static SystemContinuationEnd TryCreateOpenEnd(
            Connector connector,
            long systemId,
            string systemKey,
            string domainKey,
            string shapeKey,
            double size1,
            double size2)
        {
            double x;
            double y;
            double z;
            double dx;
            double dy;
            double dz;
            if (!TryReadConnectorPlacement(connector, out x, out y, out z, out dx, out dy, out dz))
            {
                return null;
            }

            return new SystemContinuationEnd
            {
                SystemId = systemId,
                SystemKey = systemKey,
                Domain = domainKey,
                Shape = shapeKey,
                Size1 = size1,
                Size2 = size2,
                X = x,
                Y = y,
                Z = z,
                DirectionX = dx,
                DirectionY = dy,
                DirectionZ = dz
            };
        }

        private static bool TryReadConnectorPlacement(
            Connector connector,
            out double x,
            out double y,
            out double z,
            out double dx,
            out double dy,
            out double dz)
        {
            x = 0.0;
            y = 0.0;
            z = 0.0;
            dx = 0.0;
            dy = 0.0;
            dz = 0.0;
            if (connector == null)
            {
                return false;
            }

            try
            {
                XYZ origin = connector.Origin;
                Transform coordinateSystem = connector.CoordinateSystem;
                if (origin == null || coordinateSystem == null || coordinateSystem.BasisZ == null)
                {
                    return false;
                }

                double vx = coordinateSystem.BasisZ.X;
                double vy = coordinateSystem.BasisZ.Y;
                double vz = coordinateSystem.BasisZ.Z;
                double length = Math.Sqrt(vx * vx + vy * vy + vz * vz);
                if (length < 1e-9)
                {
                    return false;
                }

                x = UnitUtils.ConvertFromInternalUnits(origin.X, UnitTypeId.Millimeters);
                y = UnitUtils.ConvertFromInternalUnits(origin.Y, UnitTypeId.Millimeters);
                z = UnitUtils.ConvertFromInternalUnits(origin.Z, UnitTypeId.Millimeters);
                dx = vx / length;
                dy = vy / length;
                dz = vz / length;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void CollectConnectedLinks(
            Connector connector,
            Domain domain,
            ConnectorProfileType shape,
            double size1,
            double size2,
            SystemEntry entry,
            Dictionary<long, SystemEntry> entriesById,
            Dictionary<long, string> systemKeys,
            Dictionary<long, HashSet<long>> elementSystems,
            HashSet<string> connectedPairs,
            List<SystemContinuationMatch> links)
        {
            ConnectorSet references;
            try
            {
                references = connector.AllRefs;
            }
            catch (Exception)
            {
                return;
            }

            if (references == null)
            {
                return;
            }

            foreach (Connector other in references)
            {
                if (other == null)
                {
                    continue;
                }

                try
                {
                    long otherOwnerId = other.Owner != null
                        ? RevitId.ToLong(other.Owner.Id)
                        : 0;
                    if (otherOwnerId <= 0 || !other.IsConnected ||
                        other.ConnectorType == ConnectorType.Logical ||
                        other.Domain == Domain.DomainUndefined ||
                        other.Domain != domain || other.Shape != shape)
                    {
                        continue;
                    }

                    double otherSize1;
                    double otherSize2;
                    TryReadConnectorSize(other, other.Shape, out otherSize1, out otherSize2);
                    if (!SystemNetworkMatcher.AreSizesCompatible(
                            size1,
                            size2,
                            otherSize1,
                            otherSize2))
                    {
                        continue;
                    }

                    HashSet<long> otherSystems;
                    if (!elementSystems.TryGetValue(otherOwnerId, out otherSystems))
                    {
                        continue;
                    }

                    foreach (long targetId in otherSystems)
                    {
                        if (targetId == entry.Id || !entriesById.ContainsKey(targetId))
                        {
                            continue;
                        }

                        if (!string.Equals(
                                systemKeys[entry.Id],
                                systemKeys[targetId],
                                StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        long firstId = Math.Min(entry.Id, targetId);
                        long secondId = Math.Max(entry.Id, targetId);
                        string pairKey =
                            firstId.ToString(CultureInfo.InvariantCulture) + ":" +
                            secondId.ToString(CultureInfo.InvariantCulture);
                        if (!connectedPairs.Add(pairKey))
                        {
                            continue;
                        }

                        links.Add(new SystemContinuationMatch
                        {
                            FirstSystemId = firstId,
                            SecondSystemId = secondId,
                            IsConnected = true
                        });
                    }
                }
                catch (Exception)
                {
                    // Пропускаем некорректную ссылку коннектора.
                }
            }
        }

        private static Dictionary<long, List<Connector>> CollectConnectorsBySystem(
            Document document,
            List<SystemEntry> entries,
            Dictionary<long, SystemEntry> entriesById)
        {
            Dictionary<long, List<Connector>> result = new Dictionary<long, List<Connector>>();
            foreach (SystemEntry entry in entries)
            {
                result[entry.Id] = new List<Connector>();
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            List<Type> curveTypes = new List<Type>
            {
                typeof(Pipe),
                typeof(FlexPipe),
                typeof(Duct),
                typeof(FlexDuct),
                typeof(CableTray),
                typeof(Conduit)
            };

            foreach (Element element in new FilteredElementCollector(document)
                         .WherePasses(new ElementMulticlassFilter(curveTypes)))
            {
                MEPCurve curve = element as MEPCurve;
                if (curve == null)
                {
                    continue;
                }

                try
                {
                    AddManagerConnectorsToSystemMap(
                        curve.ConnectorManager,
                        entriesById,
                        result,
                        seen);
                }
                catch (Exception)
                {
                    // Пропускаем недоступный менеджер соединителей.
                }
            }

            foreach (Element element in new FilteredElementCollector(document)
                         .OfClass(typeof(FamilyInstance)))
            {
                FamilyInstance instance = element as FamilyInstance;
                if (instance == null)
                {
                    continue;
                }

                try
                {
                    MEPModel model = instance.MEPModel;
                    if (model != null)
                    {
                        AddManagerConnectorsToSystemMap(
                            model.ConnectorManager,
                            entriesById,
                            result,
                            seen);
                    }
                }
                catch (Exception)
                {
                    // У семейства может не быть MEP-модели.
                }
            }

            foreach (SystemEntry entry in entries)
            {
                foreach (long elementId in CollectDirectElementIds(entry.System))
                {
                    if (elementId <= 0 || elementId == entry.Id)
                    {
                        continue;
                    }

                    Element element = null;
                    try
                    {
                        element = document.GetElement(RevitId.FromLong(elementId));
                    }
                    catch (Exception)
                    {
                        // Элемент мог быть удалён или недоступен.
                    }

                    if (element == null)
                    {
                        continue;
                    }

                    AddElementConnectorsToSystemMap(element, entry, result, seen);
                }
            }

            return result;
        }

        private static void AddManagerConnectorsToSystemMap(
            ConnectorManager manager,
            Dictionary<long, SystemEntry> entriesById,
            Dictionary<long, List<Connector>> result,
            HashSet<string> seen)
        {
            if (manager == null)
            {
                return;
            }

            ConnectorSet connectors;
            try
            {
                connectors = manager.Connectors;
            }
            catch (Exception)
            {
                return;
            }

            if (connectors == null)
            {
                return;
            }

            foreach (Connector connector in connectors)
            {
                if (connector == null)
                {
                    continue;
                }

                long systemId = 0;
                try
                {
                    MEPSystem system = connector.MEPSystem;
                    if (system != null)
                    {
                        systemId = RevitId.ToLong(system.Id);
                    }
                }
                catch (Exception)
                {
                    // У коннектора может не быть системы.
                }

                SystemEntry entry;
                if (systemId <= 0 || !entriesById.TryGetValue(systemId, out entry))
                {
                    continue;
                }

                AddConnectorToSystemMap(systemId, connector, entry, result, seen);
            }
        }

        private static void AddElementConnectorsToSystemMap(
            Element element,
            SystemEntry entry,
            Dictionary<long, List<Connector>> result,
            HashSet<string> seen)
        {
            if (element == null || entry == null)
            {
                return;
            }

            MEPCurve curve = element as MEPCurve;
            if (curve != null)
            {
                ConnectorManager curveManager = null;
                try
                {
                    curveManager = curve.ConnectorManager;
                }
                catch (Exception)
                {
                    // Менеджер недоступен.
                }

                AddManagerConnectorsToEntry(curveManager, entry, result, seen);
            }

            FamilyInstance instance = element as FamilyInstance;
            if (instance != null)
            {
                try
                {
                    MEPModel model = instance.MEPModel;
                    if (model != null)
                    {
                        AddManagerConnectorsToEntry(model.ConnectorManager, entry, result, seen);
                    }
                }
                catch (Exception)
                {
                    // У семейства может не быть MEP-модели.
                }
            }
        }

        private static void AddManagerConnectorsToEntry(
            ConnectorManager manager,
            SystemEntry entry,
            Dictionary<long, List<Connector>> result,
            HashSet<string> seen)
        {
            if (manager == null || entry == null)
            {
                return;
            }

            ConnectorSet connectors;
            try
            {
                connectors = manager.Connectors;
            }
            catch (Exception)
            {
                return;
            }

            if (connectors == null)
            {
                return;
            }

            foreach (Connector connector in connectors)
            {
                if (connector != null)
                {
                    AddConnectorToSystemMap(entry.Id, connector, entry, result, seen);
                }
            }
        }

        private static void AddConnectorToSystemMap(
            long systemId,
            Connector connector,
            SystemEntry entry,
            Dictionary<long, List<Connector>> result,
            HashSet<string> seen)
        {
            if (connector == null || entry == null)
            {
                return;
            }

            long ownerId;
            int connectorId;
            Domain domain;
            ConnectorType connectorType;
            try
            {
                ownerId = connector.Owner != null ? RevitId.ToLong(connector.Owner.Id) : 0;
                connectorId = connector.Id;
                domain = connector.Domain;
                connectorType = connector.ConnectorType;
            }
            catch (Exception)
            {
                return;
            }

            if (ownerId <= 0 || ownerId == systemId ||
                domain == Domain.DomainUndefined ||
                connectorType == ConnectorType.Logical ||
                !IsConnectorDomainForSystem(entry.System, domain))
            {
                return;
            }

            string key = systemId.ToString(CultureInfo.InvariantCulture) + ":" +
                         ownerId.ToString(CultureInfo.InvariantCulture) + ":" +
                         connectorId.ToString(CultureInfo.InvariantCulture);
            if (!seen.Add(key))
            {
                return;
            }

            List<Connector> list;
            if (!result.TryGetValue(systemId, out list))
            {
                list = new List<Connector>();
                result[systemId] = list;
            }

            list.Add(connector);
        }

        private static bool IsConnectorDomainForSystem(MEPSystem system, Domain domain)
        {
            if (system == null)
            {
                return domain != Domain.DomainUndefined;
            }

            if (system is PipingSystem)
            {
                return domain == Domain.DomainPiping;
            }

            if (system is MechanicalSystem)
            {
                return domain == Domain.DomainHvac;
            }

            if (system is ElectricalSystem)
            {
                return domain == Domain.DomainElectrical ||
                       domain == Domain.DomainCableTrayConduit;
            }

            return domain != Domain.DomainUndefined;
        }

        private static void RecordEquipment(
            Dictionary<long, HashSet<long>> equipmentBySystem,
            long systemId,
            long equipmentId)
        {
            if (systemId <= 0 || equipmentId <= 0)
            {
                return;
            }

            HashSet<long> equipment;
            if (!equipmentBySystem.TryGetValue(systemId, out equipment))
            {
                equipment = new HashSet<long>();
                equipmentBySystem[systemId] = equipment;
            }

            equipment.Add(equipmentId);
        }

        private static void CollectEquipmentLinks(
            Connector connector,
            long systemId,
            Dictionary<long, HashSet<long>> equipmentBySystem)
        {
            if (connector == null || systemId <= 0)
            {
                return;
            }

            bool isConnected;
            try
            {
                isConnected = connector.IsConnected;
            }
            catch (Exception)
            {
                return;
            }

            if (!isConnected)
            {
                return;
            }

            ConnectorSet references;
            try
            {
                references = connector.AllRefs;
            }
            catch (Exception)
            {
                return;
            }

            if (references == null)
            {
                return;
            }

            foreach (Connector other in references)
            {
                if (other == null)
                {
                    continue;
                }

                try
                {
                    Element owner = other.Owner;
                    if (!IsEquipmentElement(owner))
                    {
                        continue;
                    }

                    long equipmentId = RevitId.ToLong(owner.Id);
                    RecordEquipment(equipmentBySystem, systemId, equipmentId);
                }
                catch (Exception)
                {
                    // Пропускаем недоступную ссылку.
                }
            }
        }

        private static HashSet<long> FindCreatedSystemIds(
            Document document,
            List<SystemEntry> entries)
        {
            HashSet<long> created = new HashSet<long>();
            if (document == null || entries == null || entries.Count == 0)
            {
                return created;
            }

            Dictionary<string, long> tokenToSystemId =
                new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (SystemEntry entry in entries)
            {
                string token = SanitizeToken(entry.Token ?? string.Empty);
                if (token.Length > 0)
                {
                    tokenToSystemId[TokenDelimiter + token + TokenDelimiter] = entry.Id;
                }
            }

            if (tokenToSystemId.Count == 0)
            {
                return created;
            }

            foreach (View3D view in new FilteredElementCollector(document)
                         .OfClass(typeof(View3D))
                         .Cast<View3D>())
            {
                if (view == null || view.IsTemplate)
                {
                    continue;
                }

                ICollection<ElementId> filterIds;
                try
                {
                    filterIds = view.GetFilters();
                }
                catch (Exception)
                {
                    continue;
                }

                if (filterIds == null)
                {
                    continue;
                }

                foreach (ElementId filterId in filterIds)
                {
                    ParameterFilterElement filter =
                        document.GetElement(filterId) as ParameterFilterElement;
                    if (filter == null)
                    {
                        continue;
                    }

                    List<string> ruleStrings = new List<string>();
                    try
                    {
                        CollectFilterRuleStrings(filter.GetElementFilter(), ruleStrings);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    foreach (string ruleString in ruleStrings)
                    {
                        long systemId;
                        if (tokenToSystemId.TryGetValue(ruleString, out systemId))
                        {
                            created.Add(systemId);
                        }
                    }
                }
            }

            return created;
        }

        private static void CollectFilterRuleStrings(
            ElementFilter elementFilter,
            List<string> result)
        {
            if (elementFilter == null)
            {
                return;
            }

            ElementParameterFilter parameterFilter = elementFilter as ElementParameterFilter;
            if (parameterFilter != null)
            {
                try
                {
                    foreach (FilterRule rule in parameterFilter.GetRules())
                    {
                        FilterStringRule stringRule = rule as FilterStringRule;
                        if (stringRule != null && !string.IsNullOrEmpty(stringRule.RuleString))
                        {
                            result.Add(stringRule.RuleString);
                        }
                    }
                }
                catch (Exception)
                {
                    // Пропускаем недоступные правила фильтра.
                }

                return;
            }

            LogicalAndFilter andFilter = elementFilter as LogicalAndFilter;
            if (andFilter != null)
            {
                try
                {
                    foreach (ElementFilter child in andFilter.GetFilters())
                    {
                        CollectFilterRuleStrings(child, result);
                    }
                }
                catch (Exception)
                {
                    // Пропускаем недоступные вложенные фильтры.
                }

                return;
            }

            LogicalOrFilter orFilter = elementFilter as LogicalOrFilter;
            if (orFilter != null)
            {
                try
                {
                    foreach (ElementFilter child in orFilter.GetFilters())
                    {
                        CollectFilterRuleStrings(child, result);
                    }
                }
                catch (Exception)
                {
                    // Пропускаем недоступные вложенные фильтры.
                }
            }
        }

        private static bool IsEquipmentElement(Element element)
        {
            if (element == null || element is MEPCurve)
            {
                return false;
            }

            FamilyInstance instance = element as FamilyInstance;
            if (instance == null)
            {
                return false;
            }

            try
            {
                Category category = element.Category;
                if (category == null)
                {
                    return false;
                }

                BuiltInCategory builtInCategory =
                    (BuiltInCategory)RevitId.ToLong(category.Id);
                switch (builtInCategory)
                {
                    case BuiltInCategory.OST_PipeFitting:
                    case BuiltInCategory.OST_PipeAccessory:
                    case BuiltInCategory.OST_DuctFitting:
                    case BuiltInCategory.OST_DuctAccessory:
                    case BuiltInCategory.OST_CableTrayFitting:
                    case BuiltInCategory.OST_ConduitFitting:
                        return false;
                    default:
                        break;
                }

                return instance.MEPModel != null;
            }
            catch (Exception)
            {
                return false;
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

            if (options.Groups != null && options.Groups.Count > 0)
            {
                Dictionary<long, SystemEntry> selectedById = selectedSystems
                    .GroupBy(entry => entry.Id)
                    .ToDictionary(group => group.Key, group => group.First());
                HashSet<string> groupReserved = new HashSet<string>(
                    existingViewNames,
                    StringComparer.OrdinalIgnoreCase);

                foreach (SystemSchemeGroupOptions group in options.Groups)
                {
                    if (group == null)
                    {
                        continue;
                    }

                    string name = (group.ViewName ?? string.Empty).Trim();
                    if (name.Length == 0)
                    {
                        report.Warnings.Add("Пропущена схема сети без имени.");
                        continue;
                    }

                    if (groupReserved.Contains(name))
                    {
                        report.SkippedViewNames.Add(name);
                        continue;
                    }

                    SchemeTarget target = new SchemeTarget
                    {
                        ViewName = name
                    };

                    if (group.SystemIds != null)
                    {
                        foreach (long systemId in group.SystemIds.Distinct())
                        {
                            SystemEntry entry;
                            if (selectedById.TryGetValue(systemId, out entry))
                            {
                                target.Tokens.Add(entry.Token);
                            }
                        }
                    }

                    if (target.Tokens.Count == 0)
                    {
                        continue;
                    }

                    groupReserved.Add(name);
                    targets.Add(target);
                }

                return targets;
            }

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
