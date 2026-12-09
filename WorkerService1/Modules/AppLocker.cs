using System.Diagnostics;
using System.Text;
using ClassroomAgent.Commands;
using Microsoft.Win32;

namespace ClassroomAgent.Modules;

public sealed class AppLockerModule
{
    private const string StateKey = @"SOFTWARE\ClassroomAgent";
    private const string StateValue = "AppLockerBlocked";
    private const string AdminDir = @"C:\ProgramData\AppLockerAdmin";
    private const string OriginalPolicy = @"C:\ProgramData\AppLockerAdmin\OriginalPolicy.xml";

    public void Apply(bool block)
    {
        EnsureServiceRunning();
        Directory.CreateDirectory(AdminDir);

        // Один раз сохраняем настоящий оригинал
        if (!File.Exists(OriginalPolicy))
        {
            try
            {
                File.WriteAllText(OriginalPolicy, GetCurrentPolicyXml(), Encoding.UTF8);
            }
            catch { }
        }

        // Timestamped-бэкап
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        try
        {
            var current = GetCurrentPolicyXml();
            File.WriteAllText(
                Path.Combine(AdminDir, $"Before_{(block ? "Block" : "Unblock")}_{stamp}.xml"),
                current, Encoding.UTF8);
        }
        catch { }

        if (block)
            ApplyStrictPolicy();
        else
            ApplyClearedPolicy();

        // Состояние записываем только после успешного применения политики.
        using (var state = Registry.LocalMachine.CreateSubKey(StateKey))
            state.SetValue(StateValue, block ? 1 : 0, RegistryValueKind.DWord);
    }

    private static void EnsureServiceRunning()
    {
        Run("sc.exe", "config AppIDSvc start= auto");
        Run("sc.exe", "start AppIDSvc");
    }

    private static string GetCurrentPolicyXml()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppLockerPolicy -Local -Xml\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);

        if (string.IsNullOrWhiteSpace(output) || !output.Contains("AppLockerPolicy"))
        {
            return """
                <AppLockerPolicy Version="1">
                  <RuleCollection Type="Exe" EnforcementMode="NotConfigured"/>
                  <RuleCollection Type="Msi" EnforcementMode="NotConfigured"/>
                  <RuleCollection Type="Script" EnforcementMode="NotConfigured"/>
                  <RuleCollection Type="Dll" EnforcementMode="NotConfigured"/>
                  <RuleCollection Type="Appx" EnforcementMode="NotConfigured"/>
                </AppLockerPolicy>
                """;
        }

        return output.Trim();
    }

    private static void ApplyStrictPolicy()
    {
        // Путь, из которого сейчас запущен агент
        var ownDir = Path.GetDirectoryName(Environment.ProcessPath);
        var ownPath = string.IsNullOrEmpty(ownDir) ? null : ownDir.TrimEnd('\\') + @"\*";

        var extraPaths = new List<string>
        {
            @"C:\Program Files\ClassroomAgent\*",
            @"C:\ProgramData\ClassroomAgent\*",
            @"C:\Users\*\source\repos\*"
        };

        if (ownPath != null)
            extraPaths.Add(ownPath);

        extraPaths = extraPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Формируем строку дополнительных путей для PowerShell
        var extraPathsPs = string.Join(", ", extraPaths.Select(p => "'" + p.Replace("'", "''") + "'"));

        // Скрипт без C#-интерполяции. Плейсхолдер __EXTRA_PATHS__ заменим.
        var script = """
            $ErrorActionPreference = 'Stop'
            $d = 'C:\ProgramData\AppLockerAdmin'
            if (!(Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }

            try { [xml]$x = Get-AppLockerPolicy -Local -Xml }
            catch {
                [xml]$x = '<AppLockerPolicy Version="1"><RuleCollection Type="Exe" EnforcementMode="NotConfigured"/><RuleCollection Type="Msi" EnforcementMode="NotConfigured"/><RuleCollection Type="Script" EnforcementMode="NotConfigured"/><RuleCollection Type="Dll" EnforcementMode="NotConfigured"/><RuleCollection Type="Appx" EnforcementMode="NotConfigured"/></AppLockerPolicy>'
            }

            # Пустая локальная политика может не содержать ни одной RuleCollection.
            # Создаём все коллекции, прежде чем добавлять правила.
            foreach ($type in @('Exe', 'Msi', 'Script', 'Dll', 'Appx')) {
                $existing = $x.DocumentElement.SelectSingleNode("RuleCollection[@Type='$type']")
                if ($null -eq $existing) {
                    $collection = $x.CreateElement('RuleCollection')
                    $collection.SetAttribute('Type', $type)
                    $collection.SetAttribute('EnforcementMode', 'NotConfigured')
                    [void]$x.DocumentElement.AppendChild($collection)
                }
            }

            $cs = $x.AppLockerPolicy.RuleCollection
            foreach ($c in $cs) {
                if ($c.Type -eq 'Exe' -or $c.Type -eq 'Appx') {
                    $c.SetAttribute('EnforcementMode', 'Enabled')
                    while ($c.HasChildNodes) { [void]$c.RemoveChild($c.FirstChild) }
                } else {
                    $c.SetAttribute('EnforcementMode', 'NotConfigured')
                }
            }

            $paths = @(
                'C:\Windows\*',
                'C:\Program Files\*',
                'C:\Program Files (x86)\*',
                'C:\ProgramData\*',
                'C:\Users\*\AppData\*',
                '\\*'
            )
            $paths += @(__EXTRA_PATHS__)

            Get-CimInstance Win32_LogicalDisk -ErrorAction SilentlyContinue |
                Where-Object { $_.DriveType -eq 3 -and $_.DeviceID -ne 'C:' } |
                ForEach-Object { $paths += ($_.DeviceID + '\*') }

            $paths = $paths | Select-Object -Unique

            $exeCol = $cs | Where-Object Type -eq 'Exe'
            foreach ($q in $paths) {
                $r = $x.CreateElement('FilePathRule', $x.DocumentElement.NamespaceURI)
                $r.SetAttribute('Id', [guid]::NewGuid().ToString())
                $r.SetAttribute('Name', ('Разрешено: ' + $q))
                $r.SetAttribute('Description', 'Разрешённый путь')
                $r.SetAttribute('UserOrGroupSid', 'S-1-1-0')
                $r.SetAttribute('Action', 'Allow')
                $cnd = $x.CreateElement('Conditions', $x.DocumentElement.NamespaceURI)
                $f = $x.CreateElement('FilePathCondition', $x.DocumentElement.NamespaceURI)
                $f.SetAttribute('Path', $q)
                [void]$cnd.AppendChild($f)
                [void]$r.AppendChild($cnd)
                [void]$r.AppendChild($x.CreateElement('Exceptions', $x.DocumentElement.NamespaceURI))
                [void]$exeCol.AppendChild($r)
            }

            $appxCol = $cs | Where-Object Type -eq 'Appx'
            $ar = $x.CreateElement('FilePublisherRule', $x.DocumentElement.NamespaceURI)
            $ar.SetAttribute('Id', [guid]::NewGuid().ToString())
            $ar.SetAttribute('Name', 'Разрешить все упакованные приложения')
            $ar.SetAttribute('Description', 'Защита UWP')
            $ar.SetAttribute('UserOrGroupSid', 'S-1-1-0')
            $ar.SetAttribute('Action', 'Allow')
            $ac = $x.CreateElement('Conditions', $x.DocumentElement.NamespaceURI)
            $af = $x.CreateElement('FilePublisherCondition', $x.DocumentElement.NamespaceURI)
            $af.SetAttribute('PublisherName', '*')
            $af.SetAttribute('ProductName', '*')
            $af.SetAttribute('BinaryName', '*')
            $ab = $x.CreateElement('BinaryVersionRange', $x.DocumentElement.NamespaceURI)
            $ab.SetAttribute('LowSection', '*')
            $ab.SetAttribute('HighSection', '*')
            [void]$af.AppendChild($ab)
            [void]$ac.AppendChild($af)
            [void]$ar.AppendChild($ac)
            [void]$ar.AppendChild($x.CreateElement('Exceptions', $x.DocumentElement.NamespaceURI))
            [void]$appxCol.AppendChild($ar)

            $p = Join-Path $d 'StrictPolicy.xml'
            $x.Save($p)
            Set-AppLockerPolicy -XmlPolicy $p

            # Проверяем, что Windows действительно сохранила локальные правила.
            [xml]$verified = Get-AppLockerPolicy -Local -Xml
            $verifiedExe = $verified.AppLockerPolicy.RuleCollection | Where-Object Type -eq 'Exe'
            if ($null -eq $verifiedExe -or $verifiedExe.EnforcementMode -ne 'Enabled' -or @($verifiedExe.ChildNodes).Count -eq 0) {
                throw 'Windows не сохранила правила EXE в локальной политике AppLocker.'
            }
            """;

        script = script.Replace("__EXTRA_PATHS__", extraPathsPs);

        RunPowerShell(script);
    }

    private static void ApplyClearedPolicy()
    {
        var script = """
            $ErrorActionPreference = 'Stop'
            $d = 'C:\ProgramData\AppLockerAdmin'
            if (!(Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }

            try { [xml]$x = Get-AppLockerPolicy -Local -Xml }
            catch {
                [xml]$x = '<AppLockerPolicy Version="1"><RuleCollection Type="Exe" EnforcementMode="NotConfigured"/><RuleCollection Type="Msi" EnforcementMode="NotConfigured"/><RuleCollection Type="Script" EnforcementMode="NotConfigured"/><RuleCollection Type="Dll" EnforcementMode="NotConfigured"/><RuleCollection Type="Appx" EnforcementMode="NotConfigured"/></AppLockerPolicy>'
            }

            foreach ($type in @('Exe', 'Msi', 'Script', 'Dll', 'Appx')) {
                $existing = $x.DocumentElement.SelectSingleNode("RuleCollection[@Type='$type']")
                if ($null -eq $existing) {
                    $collection = $x.CreateElement('RuleCollection')
                    $collection.SetAttribute('Type', $type)
                    $collection.SetAttribute('EnforcementMode', 'NotConfigured')
                    [void]$x.DocumentElement.AppendChild($collection)
                }
            }

            foreach ($c in $x.AppLockerPolicy.RuleCollection) {
                $c.SetAttribute('EnforcementMode', 'NotConfigured')
                while ($c.HasChildNodes) { [void]$c.RemoveChild($c.FirstChild) }
            }

            $p = Join-Path $d 'ClearedPolicy.xml'
            $x.Save($p)
            Set-AppLockerPolicy -XmlPolicy $p
            """;

        RunPowerShell(script);
    }

    private static void RunPowerShell(string script)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command -",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var p = Process.Start(psi)!;
        p.StandardInput.Write(script);
        p.StandardInput.Close();

        var output = p.StandardOutput.ReadToEnd();
        var error = p.StandardError.ReadToEnd();
        p.WaitForExit(30000);

        if (p.ExitCode != 0)
            throw new InvalidOperationException($"PowerShell ошибка (код {p.ExitCode}): {error}\n{output}");
    }

    private static void Run(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi)!;
        p.WaitForExit(10000);
    }
}

public sealed class AppLockerCommand(
    string name, bool block, AppLockerModule module) : ICommandHandler
{
    public string Name => name;
    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    public Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        module.Apply(block);
        return Task.FromResult(new CommandResult(true,
            block ? "AppLocker включён (строгий режим)" : "AppLocker отключён (правила очищены)"));
    }
}