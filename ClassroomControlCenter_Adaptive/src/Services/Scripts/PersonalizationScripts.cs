namespace test1;

public static class PersonalizationScripts
    {
        public static string LockPersonalizationScript => @"
$ErrorActionPreference = 'SilentlyContinue'

# 1. Блокировка в HKLM (общие политики)
New-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer' -Force | Out-Null
New-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop' -Force | Out-Null
New-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -Force | Out-Null
New-Item -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' -Force | Out-Null

Set-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer' -Name 'SettingsPageVisibility' -Value 'hide:personalization;personalization-background;personalization-colors;personalization-lockscreen;themes' -Type String -Force
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop' -Name 'NoChangingWallPaper' -Value 1 -Type DWord -Force
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -Name 'NoDispBackgroundPage' -Value 1 -Type DWord -Force
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' -Name 'NoChangingLockScreen' -Value 1 -Type DWord -Force

# 2. Удаление пункта 'Персонализация' из контекстного меню рабочего стола
Remove-Item -Path 'Registry::HKEY_CLASSES_ROOT\DesktopBackground\Shell\Personalize' -Recurse -Force

# 3. Блокировка во всех загруженных профилях пользователей
Get-ChildItem 'Registry::HKEY_USERS' | Where-Object {
    $_.PSChildName -match '^S-1-5-21-' -and $_.PSChildName -notmatch '_Classes$'
} | ForEach-Object {
    $sid = $_.PSChildName
    $pExp = ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer""
    $pAd  = ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop""
    $pSys = ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\System""

    New-Item -Path $pExp -Force | Out-Null
    New-Item -Path $pAd  -Force | Out-Null
    New-Item -Path $pSys -Force | Out-Null

    Set-ItemProperty -Path $pExp -Name 'SettingsPageVisibility' -Value 'hide:personalization;personalization-background;personalization-colors;personalization-lockscreen;themes' -Type String -Force
    Set-ItemProperty -Path $pExp -Name 'NoThemesTab' -Value 1 -Type DWord -Force
    Set-ItemProperty -Path $pAd  -Name 'NoChangingWallPaper' -Value 1 -Type DWord -Force
    Set-ItemProperty -Path $pSys -Name 'NoDispBackgroundPage' -Value 1 -Type DWord -Force
}

# 4. Закрытие SystemSettings и перезапуск Explorer
Stop-Process -Name 'SystemSettings' -Force
$activeExplorer = Get-CimInstance Win32_Process -Filter ""Name = 'explorer.exe'"" | Select-Object -First 1
if ($activeExplorer) {
    Stop-Process -Id $activeExplorer.ProcessId -Force
}

'OK: Персонализация заблокирована на ' + $env:COMPUTERNAME
";

        public static string UnlockPersonalizationScript => @"
$ErrorActionPreference = 'SilentlyContinue'

# 1. Снятие скрытия страниц Параметров (HKLM)
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer' -Name 'SettingsPageVisibility'
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop' -Name 'NoChangingWallPaper'
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -Name 'NoDispBackgroundPage'
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer' -Name 'NoViewContextMenu'
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' -Name 'NoChangingLockScreen'

# 2. Восстановление ветки Персонализации в контекстном меню рабочего стола
$shellKey = 'Registry::HKEY_CLASSES_ROOT\DesktopBackground\Shell\Personalize'
New-Item -Path $shellKey -Force | Out-Null
Set-ItemProperty -Path $shellKey -Name '(Default)' -Value '@shell32.dll,-31575'
Set-ItemProperty -Path $shellKey -Name 'Icon' -Value 'imageres.dll,-115'
Set-ItemProperty -Path $shellKey -Name 'Position' -Value 'Bottom'
Set-ItemProperty -Path $shellKey -Name 'SubCommands' -Value 'SystemSettings.DesktopBackground;SystemSettings.Colors;SystemSettings.Themes;SystemSettings.LockScreen'

# 3. Очистка пользовательских политик во всех загруженных профилях
Get-ChildItem 'Registry::HKEY_USERS' | Where-Object {
    $_.PSChildName -match '^S-1-5-21-' -and $_.PSChildName -notmatch '_Classes$'
} | ForEach-Object {
    $sid = $_.PSChildName
    Remove-ItemProperty -Path ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"" -Name 'SettingsPageVisibility'
    Remove-ItemProperty -Path ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"" -Name 'NoThemesTab'
    Remove-ItemProperty -Path ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop"" -Name 'NoChangingWallPaper'
    Remove-ItemProperty -Path ""Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\System"" -Name 'NoDispBackgroundPage'
}

# 4. Закрытие SystemSettings и перезапуск Explorer
Stop-Process -Name 'SystemSettings' -Force
$activeExplorer = Get-CimInstance Win32_Process -Filter ""Name = 'explorer.exe'"" | Select-Object -First 1
if ($activeExplorer) {
    Stop-Process -Id $activeExplorer.ProcessId -Force
}

'OK: Персонализация разблокирована на ' + $env:COMPUTERNAME
";
    }
