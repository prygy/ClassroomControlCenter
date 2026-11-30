namespace test1;

public static class WinRmRunner
    {
        public static async Task<WinRmResult> InvokeRemoteAsync(
            string computerNameOrIp,
            string username,
            string password,
            string remoteScript,
            int timeoutMs = 20000)
        {
            return await Task.Run(() =>
            {
                try
                {
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                    Encoding oemEncoding = Encoding.GetEncoding(866);

                    string escapedUser = username.Replace("'", "''");
                    string escapedPass = (password ?? "").Replace("'", "''");
                    string scriptBase64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(remoteScript));

                    string wrapperScript = $@"
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$secPass = ConvertTo-SecureString '{escapedPass}' -AsPlainText -Force
$cred = New-Object System.Management.Automation.PSCredential('{escapedUser}', $secPass)
$sb = [ScriptBlock]::Create([System.Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('{scriptBase64}')))
$opt = New-PSSessionOption -SkipCACheck -SkipCNCheck -SkipRevocationCheck -OpenTimeout 5000 -OperationTimeout {timeoutMs}
Invoke-Command -ComputerName '{computerNameOrIp}' -Credential $cred -Authentication Negotiate -SessionOption $opt -ScriptBlock $sb
";
                    string wrapperEncoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapperScript));

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -NonInteractive -OutputFormat Text -ExecutionPolicy Bypass -EncodedCommand {wrapperEncoded}",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = oemEncoding,
                        StandardErrorEncoding = oemEncoding
                    };

                    using (Process proc = Process.Start(psi))
                    {
                        string output = proc.StandardOutput.ReadToEnd();
                        string error = proc.StandardError.ReadToEnd();

                        if (!proc.WaitForExit(timeoutMs + 3000))
                        {
                            try { proc.Kill(); } catch { }
                            return new WinRmResult { ExitCode = -1, Output = "", Error = "Превышен таймаут ожидания WinRM" };
                        }

                        return new WinRmResult
                        {
                            ExitCode = proc.ExitCode,
                            Output = output.Trim(),
                            Error = error.Trim()
                        };
                    }
                }
                catch (Exception ex)
                {
                    return new WinRmResult { ExitCode = -1, Output = "", Error = ex.Message };
                }
            });
        }
    }
