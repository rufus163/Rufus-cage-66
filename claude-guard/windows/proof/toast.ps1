# A notification of Windows, as the Claude app shows one
$at = 'the notifications of Windows'; try {
    [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null; [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom, ContentType = WindowsRuntime] | Out-Null
    $x = New-Object Windows.Data.Xml.Dom.XmlDocument; $x.LoadXml('<toast><visual><binding template="ToastText01"><text id="1">A notification</text></binding></visual></toast>')
    $at = 'the sender'; $id = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'; $n = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($id)
    $at = 'the setting'; "setting: $($n.Setting)"; $at = 'showing it'; $n.Show((New-Object Windows.UI.Notifications.ToastNotification $x)); 'NOTIFICATION SHOWN'
} catch { "notification refused at $($at): $($_.Exception.Message)" }
