using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Mcp;
using RevMate.Revit.UI;

namespace RevMate.Revit.Settings
{
    public partial class SettingsWindow : RevMateWindow
    {
        private const string RepositoryUrl = "https://github.com/temapromaster3000/RevMate";
        private const string IssuesUrl = "https://github.com/temapromaster3000/RevMate/issues";
        private const string ReleasesUrl = "https://github.com/temapromaster3000/RevMate/releases";

        private readonly UIApplication _uiApplication;
        private readonly McpBridgeService _mcp;
        private bool _suppressMcpEvents;

        public SettingsWindow(UIApplication uiApplication)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            _uiApplication = uiApplication;
            _mcp = PluginServices.Mcp;

            string version = PluginConstants.Version;
            HeaderVersionText.Text = version;
            VersionText.Text = version;
            RevitVersionRun.Text = uiApplication?.Application?.VersionNumber ?? "—";

            InitMcpCard();
        }

        private void InitMcpCard()
        {
            McpServerPathBox.Text = McpProtocol.ServerPath;

            _mcp?.RefreshDocumentInfo(_uiApplication?.ActiveUIDocument?.Document);

            if (_mcp != null)
            {
                _suppressMcpEvents = true;
                McpEnabledCheckBox.IsChecked = _mcp.Enabled;
                McpWriteCheckBox.IsChecked = _mcp.WriteEnabled;
                _suppressMcpEvents = false;
            }

            RefreshMcpState();
        }

        private void McpEnabled_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressMcpEvents || _mcp == null)
            {
                return;
            }

            _mcp.UpdateSettings(
                McpEnabledCheckBox.IsChecked == true,
                McpWriteCheckBox.IsChecked == true);

            _mcp.RefreshDocumentInfo(_uiApplication?.ActiveUIDocument?.Document);
            RefreshMcpState();
        }

        private void McpWrite_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressMcpEvents || _mcp == null)
            {
                return;
            }

            _mcp.UpdateSettings(
                McpEnabledCheckBox.IsChecked == true,
                McpWriteCheckBox.IsChecked == true);

            RefreshMcpState();
        }

        private void RefreshMcp_Click(object sender, RoutedEventArgs e)
        {
            RefreshMcpState();
        }

        private void RefreshMcpState()
        {
            if (_mcp == null)
            {
                McpEnabledCheckBox.IsEnabled = false;
                McpWriteCheckBox.IsEnabled = false;
                McpWriteStateText.Text = string.Empty;
                SetHint(
                    "MCP-мост недоступен: ошибка инициализации. Подробности в логе RevMate.",
                    "RevMate.Brush.Error");
                return;
            }

            bool enabled = McpEnabledCheckBox.IsChecked == true;
            bool running = _mcp.IsRunning;

            McpEnabledCheckBox.IsEnabled = true;
            McpWriteCheckBox.IsEnabled = enabled;

            if (running)
            {
                string document = _uiApplication?.ActiveUIDocument?.Document?.Title
                                  ?? "документ не открыт";
                McpStatusText.Text =
                    "Мост включён · Revit " +
                    (_uiApplication?.Application?.VersionNumber ?? "?") +
                    " · " + document;
                McpStatusText.Foreground = GetBrush("RevMate.Brush.Success");
            }
            else if (enabled)
            {
                string error = string.IsNullOrWhiteSpace(_mcp.LastError)
                    ? "не запущен"
                    : _mcp.LastError;
                McpStatusText.Text = "Мост включён, но не запущен: " + error;
                McpStatusText.Foreground = GetBrush("RevMate.Brush.Error");
            }
            else
            {
                McpStatusText.Text = "Мост выключен";
                McpStatusText.Foreground = GetBrush("RevMate.Brush.TextSecondary");
            }

            if (_mcp.WriteEnabled)
            {
                McpWriteStateText.Text = "Запись разрешена";
                McpWriteStateText.Foreground = GetBrush("RevMate.Brush.Warning");
            }
            else
            {
                McpWriteStateText.Text = "Запись запрещена";
                McpWriteStateText.Foreground = GetBrush("RevMate.Brush.TextSecondary");
            }
        }

        private void CopyPrompt_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(
                BuildConnectionPrompt(),
                "Промпт скопирован. Вставьте его в чат клиента.");
        }

        private void OpenServerFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(McpProtocol.McpDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", McpProtocol.McpDirectory)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Logger.Warn("Не удалось открыть папку сервера: " + ex.Message);
                SetHint("Не удалось открыть папку: " + ex.Message, "RevMate.Brush.Error");
            }
        }

        private async void SelfTest_Click(object sender, RoutedEventArgs e)
        {
            string executable = McpProtocol.ServerPath;
            if (!File.Exists(executable))
            {
                SetHint(
                    "Сервер не установлен: " + executable +
                    ". Запустите build-and-deploy.bat или скопируйте RevMate.McpServer.exe в эту папку.",
                    "RevMate.Brush.Error");
                return;
            }

            SetHint("Проверка подключения...", "RevMate.Brush.TextSecondary");

            (int ExitCode, string Output, string Error) result =
                await Task.Run(() => RunSelfTest(executable));

            if (result.ExitCode == 0)
            {
                int count = CountOccurrences(result.Output, "\"pid\":");
                SetHint(
                    count > 0
                        ? "Подключение работает. Экземпляров Revit с мостом: " + count + "."
                        : "Подключение работает.",
                    "RevMate.Brush.Success");
            }
            else
            {
                string message = ExtractMessage(result.Output)
                                 ?? FirstNotEmptyLine(result.Error)
                                 ?? "неизвестная ошибка";
                SetHint(
                    "Не удалось подключиться: " + message +
                    ". Журнал: " + McpCallLog.LogPath,
                    "RevMate.Brush.Error");
            }

            RefreshMcpState();
        }

        private void CopyToClipboard(string text, string successMessage)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                Clipboard.SetText(text);
                SetHint(successMessage, "RevMate.Brush.Success");
            }
            catch (Exception ex)
            {
                Logger.Warn("Не удалось скопировать в буфер обмена: " + ex.Message);
                SetHint("Не удалось скопировать: " + ex.Message, "RevMate.Brush.Error");
            }
        }

        private static (int ExitCode, string Output, string Error) RunSelfTest(string executable)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(executable, "--selftest")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                };

                using (Process process = Process.Start(info))
                {
                    if (process == null)
                    {
                        return (-1, null, "Не удалось запустить сервер.");
                    }

                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();

                    if (!process.WaitForExit(60000))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (Exception)
                        {
                            // Уже завершился.
                        }

                        return (-1, output, "Таймаут проверки: сервер не ответил за 60 с.");
                    }

                    return (process.ExitCode, output, error);
                }
            }
            catch (Exception ex)
            {
                return (-1, null, ex.Message);
            }
        }

        private static string BuildConnectionPrompt()
        {
            string executable = McpProtocol.ServerPath;
            string jsonExecutable = executable.Replace("\\", "\\\\");

            return string.Join(
                Environment.NewLine,
                new[]
                {
                    "Подключи локальный MCP-сервер RevMate к своему клиенту.",
                    string.Empty,
                    "Сервер: stdio, без аргументов",
                    "Команда: \"" + executable + "\"",
                    "Имя: revmate",
                    string.Empty,
                    "1. Если есть терминал — добавь сервер штатной командой клиента.",
                    "   opencode: opencode mcp add revmate --global -- \"" + executable +
                    "\", затем opencode reload.",
                    "   Если у клиента есть своя команда mcp add — используй её.",
                    "2. Если терминала нет, но есть доступ к файлам — добавь запись в MCP-конфиг,",
                    "   не трогая другие серверы, и назови изменённый файл.",
                    "3. Если нет ни того, ни другого — покажи мне фрагмент для моего клиента:",
                    "   { \"mcpServers\": { \"revmate\": { \"command\": \"" + jsonExecutable +
                    "\", \"args\": [] } } }",
                    "4. Проверь инструмент revmate_status.",
                    "   Если BRIDGE_NOT_FOUND — скажи включить мост в Revit → RevMate → Настройки.",
                    "5. Если клиенту нужен перезапуск — скажи об этом."
                });
        }

        private static string ExtractMessage(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            const string marker = "\"message\":\"";
            int start = json.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            start += marker.Length;
            int end = start;
            while (end < json.Length && json[end] != '"')
            {
                end++;
            }

            return json.Substring(start, end - start)
                .Replace("\\\"", "\"")
                .Replace("\\\\", "\\");
        }

        private static string FirstNotEmptyLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length == 0 ? null : lines[0];
        }

        private static int CountOccurrences(string text, string value)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(value))
            {
                return 0;
            }

            return text.Split(new[] { value }, StringSplitOptions.None).Length - 1;
        }

        private void SetHint(string text, string brushKey)
        {
            McpHintText.Text = text;
            McpHintText.Foreground = GetBrush(brushKey);
        }

        private Brush GetBrush(string key)
        {
            return (Brush)FindResource(key);
        }

        private void OpenRepository_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(RepositoryUrl);
        }

        private void OpenIssues_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(IssuesUrl);
        }

        private void OpenReleases_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(ReleasesUrl);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warn("Не удалось открыть ссылку " + url + ": " + ex.Message);
            }
        }
    }
}
