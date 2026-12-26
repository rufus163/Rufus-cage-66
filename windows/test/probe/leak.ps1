$PSStyle.OutputRendering='PlainText'
foreach ($c in 'Kerberos','Negotiate') { try {
$o=[System.Net.Security.NegotiateAuthenticationClientOptions]::new(); $o.Package=$c; $o.TargetName="HTTP/cagetest-$c-host.example.com"; $o.Credential=[Net.NetworkCredential]::new('u','p',"CAGETEST-$c.EXAMPLE.COM")
$n=[System.Net.Security.NegotiateAuthentication]::new($o); $s=[System.Net.Security.NegotiateAuthenticationStatusCode]::Completed; $b=$n.GetOutgoingBlob([byte[]]@(),[ref]$s); "$c : $s $($b.Length)" } catch { "$c : $_" } }
Add-Type -Namespace A -Name L -MemberDefinition '[DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool LookupAccountNameW(string s,string n,byte[] sid,ref int a,System.Text.StringBuilder d,ref int b,out int u);'
$a=100;$b=100;$u=0; $r=[A.L]::LookupAccountNameW($null,'cagetest-lookup.example.com\u',(New-Object byte[] 100),[ref]$a,(New-Object Text.StringBuilder 100),[ref]$b,[ref]$u); "lookup $r $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"
$x=[Security.Cryptography.X509Certificates.X509Certificate2]::new('W:\leaf.pem'); foreach ($m in $false,$true) { try { $h=[Security.Cryptography.X509Certificates.X509Chain]::new($m); $h.ChainPolicy.RevocationMode='Online'; $h.ChainPolicy.RevocationFlag='EntireChain'; "chain $m " + $h.Build($x) + ' ' + ($h.ChainStatus.Status -join ',') } catch { "chain $m : $_" } }
