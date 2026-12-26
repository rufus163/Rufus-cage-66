$PSStyle.OutputRendering='PlainText'
foreach ($c in 'default','given') { try {
$o=[System.Net.Security.NegotiateAuthenticationClientOptions]::new(); $o.Package='NTLM'; $o.TargetName='HTTP/x'; $o.Credential= if ($c -eq 'default') { [Net.CredentialCache]::DefaultNetworkCredentials } else { [Net.NetworkCredential]::new('u','p','d') }
$n=[System.Net.Security.NegotiateAuthentication]::new($o); $s=[System.Net.Security.NegotiateAuthenticationStatusCode]::Completed
$b=$n.GetOutgoingBlob([byte[]]@(),[ref]$s); "$c first: $s " + ([Text.Encoding]::ASCII.GetString([byte[]]$b) -replace '[^ -~]','.')
$b=$n.GetOutgoingBlob([Convert]::FromBase64String('TlRMTVNTUAACAAAAAgACADgAAAAFgoqiAQIDBAUGBwgAAAAAAAAAABwAHAA6AAAACgBhSgAAAA9YAAIAAgBYAAEAAgBYAAcACAAAgPIeZFrbAQAAAAA='),[ref]$s); "$c second: $s " + ([Text.Encoding]::Unicode.GetString([byte[]]$b) -replace '[^ -~]','.')
} catch { "$c : $_" } }
