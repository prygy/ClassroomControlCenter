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
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false); Get-AppLockerPolicy -Local -Xml\"",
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
        var policyPath = Path.Combine(AppContext.BaseDirectory, "Policies", "StrictPolicy.xml");
        if (!File.Exists(policyPath))
            throw new FileNotFoundException("Не найден подготовленный файл политики AppLocker.", policyPath);

        var script = """
            $ErrorActionPreference = 'Stop'
            $policyPath = '__POLICY_PATH__'
            $adminDir = 'C:\ProgramData\ClassroomAgent\Policies'
            if (!(Test-Path -LiteralPath $policyPath -PathType Leaf)) {
                throw "Не найден файл политики: $policyPath"
            }

            $policy = New-Object System.Xml.XmlDocument
            $policy.PreserveWhitespace = $true
            $policy.Load($policyPath)
            $exe = @($policy.AppLockerPolicy.RuleCollection | Where-Object { $_.Type -eq 'Exe' }) | Select-Object -First 1
            $appx = @($policy.AppLockerPolicy.RuleCollection | Where-Object { $_.Type -eq 'Appx' }) | Select-Object -First 1
            if ($null -eq $exe -or $exe.GetAttribute('EnforcementMode') -ne 'Enabled' -or $exe.ChildNodes.Count -eq 0) {
                throw 'Подготовленный XML не содержит включённые правила EXE.'
            }
            if ($null -eq $appx -or $appx.GetAttribute('EnforcementMode') -ne 'Enabled' -or $appx.ChildNodes.Count -eq 0) {
                throw 'Подготовленный XML не содержит включённые правила Appx.'
            }

            if (!(Test-Path -LiteralPath $adminDir)) {
                New-Item -ItemType Directory -Path $adminDir -Force | Out-Null
            }

            Set-Service -Name AppIDSvc -StartupType Automatic
            Start-Service -Name AppIDSvc -ErrorAction Stop
            Set-AppLockerPolicy -XmlPolicy $policyPath

            [xml]$verified = Get-AppLockerPolicy -Local -Xml
            $verifiedExe = @($verified.AppLockerPolicy.RuleCollection | Where-Object { $_.Type -eq 'Exe' }) | Select-Object -First 1
            $verifiedAppx = @($verified.AppLockerPolicy.RuleCollection | Where-Object { $_.Type -eq 'Appx' }) | Select-Object -First 1
            if ($null -eq $verifiedExe -or $verifiedExe.GetAttribute('EnforcementMode') -ne 'Enabled' -or $verifiedExe.ChildNodes.Count -eq 0) {
                throw 'Windows не сохранила включённые правила EXE в локальной политике AppLocker.'
            }
            if ($null -eq $verifiedAppx -or $verifiedAppx.GetAttribute('EnforcementMode') -ne 'Enabled' -or $verifiedAppx.ChildNodes.Count -eq 0) {
                throw 'Windows не сохранила включённые правила Appx в локальной политике AppLocker.'
            }

            Copy-Item -LiteralPath $policyPath -Destination (Join-Path $adminDir 'AppliedStrictPolicy.xml') -Force
            """;

        script = script.Replace("__POLICY_PATH__", policyPath.Replace("'", "''"));
        RunPowerShell(script);
    }

    private static void ApplyClearedPolicy()
    {
        var script = """
            $ErrorActionPreference = 'Stop'
            $adminDir = 'C:\ProgramData\ClassroomAgent\Policies'
            if (!(Test-Path -LiteralPath $adminDir)) {
                New-Item -ItemType Directory -Path $adminDir -Force | Out-Null
            }

            try { [xml]$policy = Get-AppLockerPolicy -Local -Xml }
            catch {
                [xml]$policy = '<AppLockerPolicy Version="1"><RuleCollection Type="Exe" EnforcementMode="NotConfigured"/><RuleCollection Type="Msi" EnforcementMode="NotConfigured"/><RuleCollection Type="Script" EnforcementMode="NotConfigured"/><RuleCollection Type="Dll" EnforcementMode="NotConfigured"/><RuleCollection Type="Appx" EnforcementMode="NotConfigured"/></AppLockerPolicy>'
            }

            foreach ($type in @('Exe', 'Msi', 'Script', 'Dll', 'Appx')) {
                $collection = $policy.DocumentElement.SelectSingleNode("RuleCollection[@Type='$type']")
                if ($null -eq $collection) {
                    $collection = $policy.CreateElement('RuleCollection')
                    $collection.SetAttribute('Type', $type)
                    [void]$policy.DocumentElement.AppendChild($collection)
                }
                $collection.SetAttribute('EnforcementMode', 'NotConfigured')
                while ($collection.HasChildNodes) { [void]$collection.RemoveChild($collection.FirstChild) }
            }

            $clearPath = Join-Path $adminDir 'ClearedPolicy.xml'
            $policy.Save($clearPath)
            Set-AppLockerPolicy -XmlPolicy $clearPath

            [xml]$verified = Get-AppLockerPolicy -Local -Xml
            $verifiedExe = @($verified.AppLockerPolicy.RuleCollection | Where-Object { $_.Type -eq 'Exe' }) | Select-Object -First 1
            if ($null -ne $verifiedExe -and
                ($verifiedExe.GetAttribute('EnforcementMode') -ne 'NotConfigured' -or $verifiedExe.ChildNodes.Count -ne 0)) {
                throw 'Windows не подтвердила отключение правил EXE AppLocker.'
            }
            """;

        RunPowerShell(script);
    }

    private static void RunPowerShell(string script)
    {
        // Force UTF-8 for PowerShell output/errors so Russian diagnostics stay readable.
        script = "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)\r\n" + script;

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

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Не удалось запустить PowerShell.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        process.StandardInput.Write(script);
        process.StandardInput.Close();

        if (!process.WaitForExit(60000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("Применение политики AppLocker превысило 60 секунд.");
        }

        Task.WaitAll(outputTask, errorTask);
        string output = outputTask.Result;
        string error = errorTask.Result;

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"PowerShell ошибка (код {process.ExitCode}): {error}\n{output}");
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