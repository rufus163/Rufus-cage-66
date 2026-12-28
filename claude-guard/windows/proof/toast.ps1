# A notification of Windows, as the Claude app shows one
try {
    [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null; $x = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent(5); $x.GetElementsByTagName('text')[0].AppendChild($x.CreateTextNode('A notification')) | Out-Null
    $id = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'; $n = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($id); "setting: $($n.Setting)"; $n.Show((New-Object Windows.UI.Notifications.ToastNotification $x)); 'NOTIFICATION SHOWN'
} catch { "notification refused: $($_.Exception.Message)" }
