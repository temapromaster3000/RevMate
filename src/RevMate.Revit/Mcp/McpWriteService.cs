using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Операции записи preview/apply: параметры, листы, размещение видов,
    /// создание видов и спецификаций. Применение — одна транзакция (один Ctrl+Z).
    /// </summary>
    internal sealed class McpWriteService
    {
        private readonly McpPreviewStore _previews = new McpPreviewStore();

        public void ClearPreviews()
        {
            _previews.Clear();
        }

        // ---------- set_parameters ----------

        public McpSetParametersPreviewResult PreviewSetParameters(
            Document document,
            PreviewSetParametersArgs args)
        {
            if (args == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не переданы аргументы preview_set_parameters.");
            }

            if (args.ElementId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "elementId должен быть положительным числом.");
            }

            if (args.Changes == null || args.Changes.Count == 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Передайте хотя бы одно изменение параметра.");
            }

            if (args.Changes.Count > 50)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "За один preview можно изменить не больше 50 параметров.");
            }

            Element element = ElementService.RequireElement(document, args.ElementId);
            List<string> warnings = new List<string>();
            CheckElementForPreview(document, element.Id, warnings);

            SetParametersPlan plan = new SetParametersPlan
            {
                ElementId = args.ElementId,
                Items = new List<SetParameterItem>()
            };
            List<McpParameterChangePreview> previews = new List<McpParameterChangePreview>();
            HashSet<long> seen = new HashSet<long>();

            foreach (ParameterChangeArgs change in args.Changes)
            {
                if (change == null)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "Пустое изменение параметра в changes.");
                }

                Parameter parameter = ParameterService.RequireParameter(
                    element,
                    change.Name,
                    change.ParameterId);
                ParameterService.RequireWritable(parameter);
                ParameterService.ValidateValue(document, parameter, change.Value);

                long parameterId = RevitId.ToLong(parameter.Id);
                if (!seen.Add(parameterId))
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "Параметр «" + parameter.Definition.Name +
                        "» указан в changes несколько раз.");
                }

                string oldValue = ParameterService.GetValueText(parameter);
                plan.Items.Add(new SetParameterItem
                {
                    ParameterId = (int)parameterId,
                    Name = parameter.Definition.Name,
                    OldValue = oldValue,
                    Value = change.Value
                });

                previews.Add(new McpParameterChangePreview
                {
                    ParameterId = parameterId,
                    Name = parameter.Definition.Name,
                    StorageType = parameter.StorageType.ToString(),
                    OldValue = oldValue,
                    NewValue = change.Value
                });
            }

            if (element is ElementType)
            {
                warnings.Add("Элемент является типом: изменение затронет все экземпляры этого типа.");
            }

            long expiresUtcMs;
            string previewId = _previews.Add(document, "set_parameters", plan, out expiresUtcMs);

            return new McpSetParametersPreviewResult
            {
                PreviewId = previewId,
                ExpiresUtcMs = expiresUtcMs,
                ElementId = RevitId.ToLong(element.Id),
                ElementName = SafeElementName(element),
                Changes = previews,
                Warnings = warnings
            };
        }

        public McpApplyResult ApplySetParameters(Document document, string previewId)
        {
            SetParametersPlan plan = (SetParametersPlan)_previews.Take(
                previewId,
                document,
                "set_parameters");

            Element element = ElementService.RequireElement(document, plan.ElementId);
            EnsureElementForApply(document, element.Id);

            foreach (SetParameterItem item in plan.Items)
            {
                Parameter parameter = ParameterService.RequireParameter(element, null, item.ParameterId);
                ParameterService.RequireWritable(parameter);
                ParameterService.ValidateValue(document, parameter, item.Value);

                string currentValue = ParameterService.GetValueText(parameter);
                if (!string.Equals(currentValue, item.OldValue, StringComparison.Ordinal))
                {
                    throw new RevitServiceException(
                        McpErrorCodes.PreviewExpired,
                        "Параметр «" + item.Name +
                        "» изменился после preview. Вызовите preview_set_parameters заново.");
                }
            }

            ExecuteInTransaction(document, "RevMate: изменить параметры", () =>
            {
                foreach (SetParameterItem item in plan.Items)
                {
                    Parameter parameter = ParameterService.RequireParameter(element, null, item.ParameterId);
                    ParameterService.RequireWritable(parameter);
                    ParameterService.ApplyValue(parameter, item.Value);
                }
            });

            List<McpParameterChangePreview> applied = new List<McpParameterChangePreview>();
            foreach (SetParameterItem item in plan.Items)
            {
                Parameter parameter = ParameterService.RequireParameter(element, null, item.ParameterId);
                applied.Add(new McpParameterChangePreview
                {
                    ParameterId = item.ParameterId,
                    Name = item.Name,
                    StorageType = parameter.StorageType.ToString(),
                    OldValue = item.OldValue,
                    NewValue = ParameterService.GetValueText(parameter)
                });
            }

            return new McpApplyResult
            {
                PreviewId = previewId,
                Operation = "set_parameters",
                ElementId = RevitId.ToLong(element.Id),
                Name = SafeElementName(element),
                Summary = "Изменено параметров: " + applied.Count + ".",
                Changes = applied,
                Warnings = new List<string>()
            };
        }

        // ---------- create_sheet ----------

        public McpCreateSheetPreviewResult PreviewCreateSheet(
            Document document,
            PreviewCreateSheetArgs args)
        {
            if (args == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не переданы аргументы preview_create_sheet.");
            }

            string number = RequireText(args.Number, "number");
            string name = RequireText(args.Name, "name");
            CheckUniqueSheetNumber(document, number);

            List<string> warnings = new List<string>();
            FamilySymbol titleBlock = null;

            if (args.TitleBlockId.HasValue && args.TitleBlockId.Value != 0)
            {
                if (args.TitleBlockId.Value < 0)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "titleBlockId должен быть положительным числом или отсутствовать.");
                }

                titleBlock = RequireTitleBlock(document, args.TitleBlockId.Value);
            }
            else
            {
                warnings.Add("Штамп не указан: лист будет создан без основной надписи.");
            }

            if (SheetNameExists(document, name))
            {
                warnings.Add("Лист с именем «" + name + "» уже существует.");
            }

            CreateSheetPlan plan = new CreateSheetPlan
            {
                Number = number,
                Name = name,
                TitleBlockId = titleBlock == null ? 0 : (int)RevitId.ToLong(titleBlock.Id)
            };

            long expiresUtcMs;
            string previewId = _previews.Add(document, "create_sheet", plan, out expiresUtcMs);

            return new McpCreateSheetPreviewResult
            {
                PreviewId = previewId,
                ExpiresUtcMs = expiresUtcMs,
                Number = number,
                Name = name,
                TitleBlockId = titleBlock == null ? 0 : RevitId.ToLong(titleBlock.Id),
                TitleBlockName = titleBlock == null ? null : titleBlock.Name,
                Warnings = warnings
            };
        }

        public McpApplyResult ApplyCreateSheet(Document document, string previewId)
        {
            CreateSheetPlan plan = (CreateSheetPlan)_previews.Take(
                previewId,
                document,
                "create_sheet");

            CheckUniqueSheetNumber(document, plan.Number);
            if (plan.TitleBlockId > 0)
            {
                RequireTitleBlock(document, plan.TitleBlockId);
            }

            ViewSheet sheet = null;
            ExecuteInTransaction(document, "RevMate: создать лист", () =>
            {
                ElementId titleBlockId = plan.TitleBlockId > 0
                    ? RevitId.FromInt(plan.TitleBlockId)
                    : null;
                sheet = SheetService.CreateSheet(document, plan.Number, plan.Name, titleBlockId);
            });

            return new McpApplyResult
            {
                PreviewId = previewId,
                Operation = "create_sheet",
                ElementId = RevitId.ToLong(sheet.Id),
                Name = sheet.Name,
                Summary = "Создан лист " + sheet.SheetNumber + " — " + sheet.Name + ".",
                Changes = null,
                Warnings = new List<string>()
            };
        }

        // ---------- place_view ----------

        public McpPlaceViewPreviewResult PreviewPlaceView(
            Document document,
            PreviewPlaceViewArgs args)
        {
            if (args == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не переданы аргументы preview_place_view.");
            }

            if (args.ViewId <= 0 || args.SheetId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "viewId и sheetId должны быть положительными числами.");
            }

            ValidatePoint(args.X, args.Y);

            View view = RequirePlaceableView(document, args.ViewId);
            ViewSheet sheet = RequireSheet(document, args.SheetId);
            EnsureViewNotPlaced(document, view);

            ForgeTypeId lengthUnitId = GetLengthUnitId(document);
            string lengthUnit = DocumentService.GetLengthUnitLabel(document);
            double xInternal = UnitUtils.ConvertToInternalUnits(args.X, lengthUnitId);
            double yInternal = UnitUtils.ConvertToInternalUnits(args.Y, lengthUnitId);

            PlaceViewPlan plan = new PlaceViewPlan
            {
                ViewId = args.ViewId,
                SheetId = args.SheetId,
                XInternal = xInternal,
                YInternal = yInternal,
                X = args.X,
                Y = args.Y
            };

            long expiresUtcMs;
            string previewId = _previews.Add(document, "place_view", plan, out expiresUtcMs);

            return new McpPlaceViewPreviewResult
            {
                PreviewId = previewId,
                ExpiresUtcMs = expiresUtcMs,
                ViewId = RevitId.ToLong(view.Id),
                ViewName = view.Name,
                SheetId = RevitId.ToLong(sheet.Id),
                SheetNumber = sheet.SheetNumber,
                SheetName = sheet.Name,
                X = args.X,
                Y = args.Y,
                LengthUnit = lengthUnit,
                Warnings = new List<string>()
            };
        }

        public McpApplyResult ApplyPlaceView(Document document, string previewId)
        {
            PlaceViewPlan plan = (PlaceViewPlan)_previews.Take(
                previewId,
                document,
                "place_view");

            View view = RequirePlaceableView(document, plan.ViewId);
            ViewSheet sheet = RequireSheet(document, plan.SheetId);
            EnsureViewNotPlaced(document, view);

            Viewport viewport = null;
            ExecuteInTransaction(document, "RevMate: разместить вид на листе", () =>
            {
                viewport = SheetService.PlaceView(
                    document,
                    sheet,
                    view,
                    new XYZ(plan.XInternal, plan.YInternal, 0));
            });

            return new McpApplyResult
            {
                PreviewId = previewId,
                Operation = "place_view",
                ElementId = RevitId.ToLong(viewport.Id),
                Name = view.Name,
                Summary = "Вид «" + view.Name + "» размещён на листе " +
                          sheet.SheetNumber + " — " + sheet.Name + ".",
                Changes = null,
                Warnings = new List<string>()
            };
        }

        // ---------- create_view ----------

        public McpCreateViewPreviewResult PreviewCreateView(
            Document document,
            PreviewCreateViewArgs args)
        {
            if (args == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не переданы аргументы preview_create_view.");
            }

            if (args.LevelId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "levelId должен быть положительным числом.");
            }

            string name = RequireText(args.Name, "name");
            CheckUniqueViewName(document, name);

            Level level = RequireLevel(document, args.LevelId);
            ViewFamilyType type = ResolveViewFamilyType(document, args.ViewFamilyTypeId);

            CreateViewPlanData plan = new CreateViewPlanData
            {
                LevelId = args.LevelId,
                ViewFamilyTypeId = (int)RevitId.ToLong(type.Id),
                Name = name
            };

            long expiresUtcMs;
            string previewId = _previews.Add(document, "create_view", plan, out expiresUtcMs);

            return new McpCreateViewPreviewResult
            {
                PreviewId = previewId,
                ExpiresUtcMs = expiresUtcMs,
                Name = name,
                LevelId = RevitId.ToLong(level.Id),
                LevelName = level.Name,
                ViewFamilyTypeId = RevitId.ToLong(type.Id),
                ViewFamilyTypeName = type.Name,
                Warnings = new List<string>()
            };
        }

        public McpApplyResult ApplyCreateView(Document document, string previewId)
        {
            CreateViewPlanData plan = (CreateViewPlanData)_previews.Take(
                previewId,
                document,
                "create_view");

            Level level = RequireLevel(document, plan.LevelId);
            ViewFamilyType type = ResolveViewFamilyType(document, plan.ViewFamilyTypeId);
            CheckUniqueViewName(document, plan.Name);

            ViewPlan view = null;
            ExecuteInTransaction(document, "RevMate: создать вид", () =>
            {
                view = ViewService.CreatePlan(
                    document,
                    type.Id,
                    level.Id,
                    plan.Name);
            });

            return new McpApplyResult
            {
                PreviewId = previewId,
                Operation = "create_view",
                ElementId = RevitId.ToLong(view.Id),
                Name = view.Name,
                Summary = "Создан вид «" + view.Name + "» (" + view.ViewType + ").",
                Changes = null,
                Warnings = new List<string>()
            };
        }

        // ---------- create_schedule ----------

        public McpCreateSchedulePreviewResult PreviewCreateSchedule(
            Document document,
            PreviewCreateScheduleArgs args)
        {
            if (args == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не переданы аргументы preview_create_schedule.");
            }

            string name = RequireText(args.Name, "name");
            CheckUniqueViewName(document, name);
            Category category = RequireCategory(document, args.CategoryId);

            CreateSchedulePlanData plan = new CreateSchedulePlanData
            {
                CategoryId = args.CategoryId,
                Name = name
            };

            long expiresUtcMs;
            string previewId = _previews.Add(document, "create_schedule", plan, out expiresUtcMs);

            return new McpCreateSchedulePreviewResult
            {
                PreviewId = previewId,
                ExpiresUtcMs = expiresUtcMs,
                Name = name,
                CategoryId = RevitId.ToLong(category.Id),
                CategoryName = category.Name,
                Warnings = new List<string>
                {
                    "Спецификация создаётся без полей; поля можно добавить в Revit."
                }
            };
        }

        public McpApplyResult ApplyCreateSchedule(Document document, string previewId)
        {
            CreateSchedulePlanData plan = (CreateSchedulePlanData)_previews.Take(
                previewId,
                document,
                "create_schedule");

            Category category = RequireCategory(document, plan.CategoryId);
            CheckUniqueViewName(document, plan.Name);

            ViewSchedule schedule = null;
            ExecuteInTransaction(document, "RevMate: создать спецификацию", () =>
            {
                schedule = ViewService.CreateSchedule(
                    document,
                    category.Id,
                    plan.Name);
            });

            return new McpApplyResult
            {
                PreviewId = previewId,
                Operation = "create_schedule",
                ElementId = RevitId.ToLong(schedule.Id),
                Name = schedule.Name,
                Summary = "Создана спецификация «" + schedule.Name + "» по категории «" +
                          category.Name + "».",
                Changes = null,
                Warnings = new List<string>()
            };
        }

        // ---------- validation helpers ----------

        private static void CheckElementForPreview(
            Document document,
            ElementId elementId,
            List<string> warnings)
        {
            if (!document.IsWorkshared)
            {
                return;
            }

            CheckoutStatus status = WorksharingUtils.GetCheckoutStatus(document, elementId);
            if (status == CheckoutStatus.OwnedByOtherUser)
            {
                throw new RevitServiceException(
                    McpErrorCodes.WorksharingBusy,
                    "Элемент занят другим пользователем в файл-хранилище.");
            }

            if (status == CheckoutStatus.NotOwned)
            {
                warnings.Add("Элемент не взят в работу; apply попробует взять его в файл-хранилище.");
            }
        }

        private static void EnsureElementForApply(Document document, ElementId elementId)
        {
            if (!document.IsWorkshared)
            {
                return;
            }

            CheckoutStatus status = WorksharingUtils.GetCheckoutStatus(document, elementId);
            if (status == CheckoutStatus.OwnedByOtherUser)
            {
                throw new RevitServiceException(
                    McpErrorCodes.WorksharingBusy,
                    "Элемент занят другим пользователем в файл-хранилище.");
            }

            if (status == CheckoutStatus.NotOwned)
            {
                try
                {
                    WorksharingUtils.CheckoutElements(document, new List<ElementId> { elementId });
                }
                catch (Exception ex)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.WorksharingBusy,
                        "Не удалось взять элемент в работу: " + ex.Message);
                }

                status = WorksharingUtils.GetCheckoutStatus(document, elementId);
                if (status != CheckoutStatus.OwnedByCurrentUser)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.WorksharingBusy,
                        "Элемент не удалось взять в работу в файл-хранилище.");
                }
            }
        }

        private static string RequireText(string value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Поле " + field + " не должно быть пустым.");
            }

            return value.Trim();
        }

        private static void ValidatePoint(double x, double y)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) ||
                double.IsNaN(y) || double.IsInfinity(y))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Координаты x и y должны быть конечными числами.");
            }
        }

        private static ForgeTypeId GetLengthUnitId(Document document)
        {
            return document.GetUnits()
                .GetFormatOptions(SpecTypeId.Length)
                .GetUnitTypeId();
        }

        private static string SafeElementName(Element element)
        {
            try
            {
                return element.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void CheckUniqueSheetNumber(Document document, string number)
        {
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(ViewSheet));

            foreach (Element element in collector)
            {
                ViewSheet sheet = element as ViewSheet;
                if (sheet == null)
                {
                    continue;
                }

                if (string.Equals(sheet.SheetNumber, number, StringComparison.OrdinalIgnoreCase))
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "Номер листа «" + number + "» уже занят.");
                }
            }
        }

        private static bool SheetNameExists(Document document, string name)
        {
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(ViewSheet));

            foreach (Element element in collector)
            {
                ViewSheet sheet = element as ViewSheet;
                if (sheet != null &&
                    string.Equals(sheet.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void CheckUniqueViewName(Document document, string name)
        {
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(View));

            foreach (Element element in collector)
            {
                View view = element as View;
                if (view != null &&
                    string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "Вид с именем «" + name + "» уже существует.");
                }
            }
        }

        private static FamilySymbol RequireTitleBlock(Document document, int titleBlockId)
        {
            Element element = document.GetElement(RevitId.FromInt(titleBlockId));
            if (element == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Тип основной надписи с id " + titleBlockId + " не найден.");
            }

            FamilySymbol symbol = element as FamilySymbol;
            ElementId titleBlockCategoryId = RevitId.FromInt((int)BuiltInCategory.OST_TitleBlocks);
            if (symbol == null ||
                symbol.Category == null ||
                !symbol.Category.Id.Equals(titleBlockCategoryId))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Элемент с id " + titleBlockId + " не является типом основной надписи.");
            }

            return symbol;
        }

        private static View RequirePlaceableView(Document document, int viewId)
        {
            Element element = document.GetElement(RevitId.FromInt(viewId));
            View view = element as View;
            if (view == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Вид с id " + viewId + " не найден в документе.");
            }

            if (view.IsTemplate)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Шаблон вида нельзя разместить на листе.");
            }

            if (!ViewService.IsGraphicalView(view.ViewType) || view is ViewSheet)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Вид «" + view.Name + "» (" + view.ViewType +
                    ") нельзя разместить на листе через Viewport.");
            }

            return view;
        }

        private static ViewSheet RequireSheet(Document document, int sheetId)
        {
            Element element = document.GetElement(RevitId.FromInt(sheetId));
            ViewSheet sheet = element as ViewSheet;
            if (sheet == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Лист с id " + sheetId + " не найден в документе.");
            }

            if (sheet.IsTemplate)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Шаблон листа нельзя использовать для размещения вида.");
            }

            if (sheet.IsPlaceholder)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Placeholder-лист нельзя использовать для размещения вида.");
            }

            return sheet;
        }

        private static void EnsureViewNotPlaced(Document document, View view)
        {
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(Viewport));

            foreach (Element element in collector)
            {
                Viewport viewport = element as Viewport;
                if (viewport == null || !viewport.ViewId.Equals(view.Id))
                {
                    continue;
                }

                ViewSheet existingSheet = document.GetElement(viewport.SheetId) as ViewSheet;
                string sheetLabel = existingSheet == null
                    ? "?"
                    : existingSheet.SheetNumber + " — " + existingSheet.Name;

                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Вид «" + view.Name + "» уже размещён на листе " + sheetLabel + ".");
            }
        }

        private static Level RequireLevel(Document document, int levelId)
        {
            Level level = document.GetElement(RevitId.FromInt(levelId)) as Level;
            if (level == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Уровень с id " + levelId + " не найден в документе.");
            }

            return level;
        }

        private static ViewFamilyType ResolveViewFamilyType(Document document, int? typeId)
        {
            if (typeId.HasValue && typeId.Value != 0)
            {
                if (typeId.Value < 0)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "viewFamilyTypeId должен быть положительным числом или отсутствовать.");
                }

                ViewFamilyType type = document.GetElement(RevitId.FromInt(typeId.Value)) as ViewFamilyType;
                if (type == null)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.ElementNotFound,
                        "Тип вида с id " + typeId.Value + " не найден в документе.");
                }

                return type;
            }

            ViewFamilyType defaultType = ViewService.GetDefaultFloorPlanType(document);
            if (defaultType == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "В документе не найден тип вида «План этажа». Укажите viewFamilyTypeId.");
            }

            return defaultType;
        }

        private static Category RequireCategory(Document document, int categoryId)
        {
            Category category = Category.GetCategory(document, RevitId.FromInt(categoryId));
            if (category == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Категория с id " + categoryId + " не найдена.");
            }

            return category;
        }

        // ---------- transaction ----------

        private static void ExecuteInTransaction(Document document, string title, Action action)
        {
            WriteFailurePreprocessor preprocessor = new WriteFailurePreprocessor();

            using (TransactionGroup group = new TransactionGroup(document, title))
            {
                group.Start();

                try
                {
                    using (Transaction transaction = new Transaction(document, title))
                    {
                        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
                        options.SetFailuresPreprocessor(preprocessor);
                        options.SetClearAfterRollback(true);
                        transaction.SetFailureHandlingOptions(options);

                        transaction.Start();
                        action();

                        TransactionStatus status = transaction.Commit();
                        if (status != TransactionStatus.Committed)
                        {
                            throw new RevitServiceException(
                                McpErrorCodes.InvalidArgument,
                                string.IsNullOrWhiteSpace(preprocessor.ErrorText)
                                    ? "Revit отклонил изменение."
                                    : preprocessor.ErrorText);
                        }
                    }

                    TransactionStatus groupStatus = group.Assimilate();
                    if (groupStatus != TransactionStatus.Committed)
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.Internal,
                            "Revit не подтвердил группу транзакций.");
                    }
                }
                catch (RevitServiceException)
                {
                    TryRollback(group);
                    throw;
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException ex)
                {
                    TryRollback(group);
                    throw new RevitServiceException(McpErrorCodes.InvalidArgument, ex.Message);
                }
                catch (Exception ex)
                {
                    TryRollback(group);
                    if (!string.IsNullOrWhiteSpace(preprocessor.ErrorText))
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.InvalidArgument,
                            preprocessor.ErrorText);
                    }

                    throw new RevitServiceException(
                        McpErrorCodes.Internal,
                        "Ошибка Revit при записи: " + ex.Message);
                }
            }
        }

        private static void TryRollback(TransactionGroup group)
        {
            try
            {
                group.RollBack();
            }
            catch (Exception)
            {
                // Группа уже закрыта.
            }
        }

        private sealed class WriteFailurePreprocessor : IFailuresPreprocessor
        {
            public string ErrorText { get; private set; }

            public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
            {
                IList<FailureMessageAccessor> failures = failuresAccessor.GetFailureMessages();
                foreach (FailureMessageAccessor failure in failures)
                {
                    if (failure.GetSeverity() == FailureSeverity.Warning)
                    {
                        failuresAccessor.DeleteWarning(failure);
                    }
                    else
                    {
                        if (ErrorText == null)
                        {
                            ErrorText = failure.GetDescriptionText();
                        }

                        return FailureProcessingResult.ProceedWithRollBack;
                    }
                }

                return FailureProcessingResult.Continue;
            }
        }

        // ---------- plans ----------

        private sealed class SetParametersPlan
        {
            public int ElementId { get; set; }
            public List<SetParameterItem> Items { get; set; }
        }

        private sealed class SetParameterItem
        {
            public int ParameterId { get; set; }
            public string Name { get; set; }
            public string OldValue { get; set; }
            public string Value { get; set; }
        }

        private sealed class CreateSheetPlan
        {
            public string Number { get; set; }
            public string Name { get; set; }
            public int TitleBlockId { get; set; }
        }

        private sealed class PlaceViewPlan
        {
            public int ViewId { get; set; }
            public int SheetId { get; set; }
            public double XInternal { get; set; }
            public double YInternal { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
        }

        private sealed class CreateViewPlanData
        {
            public int LevelId { get; set; }
            public int ViewFamilyTypeId { get; set; }
            public string Name { get; set; }
        }

        private sealed class CreateSchedulePlanData
        {
            public int CategoryId { get; set; }
            public string Name { get; set; }
        }
    }
}
