import ctypes as c, socket
from ctypes import wintypes as w
s=c.WinDLL("secur32",use_last_error=True); a=c.WinDLL("advapi32",use_last_error=True); k=c.WinDLL("kernel32",use_last_error=True); n=c.WinDLL("netapi32")
for f in (1,2,3,6,7,8,9,10,12):
    b=c.create_unicode_buffer(300); z=w.DWORD(300); r=s.GetUserNameExW(f,b,c.byref(z)); print("GetUserNameEx",f,r and b.value or c.get_last_error(),end="; ")
b=c.create_unicode_buffer(300); z=w.DWORD(300); r=a.GetUserNameW(b,c.byref(z)); print("\nGetUserName",r and b.value or c.get_last_error())
b=c.create_unicode_buffer(300); z=w.DWORD(300); r=s.GetComputerObjectNameW(2,b,c.byref(z)); print("GetComputerObjectName",r and b.value or c.get_last_error())
k.GetCurrentProcess.restype=w.HANDLE; t=w.HANDLE(); print("token",a.OpenProcessToken(w.HANDLE(-1),8,c.byref(t)))
i=(c.c_byte*200)(); a.GetTokenInformation(t,1,i,200,c.byref(z)); sid=c.cast(i,c.POINTER(c.c_void_p))[0]
def look(what,p):
    x=c.create_unicode_buffer(300); y=c.create_unicode_buffer(300); m=w.DWORD(300); o=w.DWORD(300); e=w.DWORD(); r=a.LookupAccountSidW(None,c.c_void_p(p) if isinstance(p,int) else p,x,c.byref(m),y,c.byref(o),c.byref(e)); print("LookupAccountSid",what,r and (x.value,y.value) or c.get_last_error())
look("me",sid)
q=c.create_string_buffer(100); z=w.DWORD(100); print("LookupAccountName",a.LookupAccountNameW(None,"Administrators",q,c.byref(z),c.create_unicode_buffer(300),c.byref(w.DWORD(300)),c.byref(w.DWORD())) or c.get_last_error())
class O(c.Structure): _fields_=[("l",w.DWORD),("r",w.HANDLE),("n",c.c_void_p),("a",w.DWORD),("s",c.c_void_p),("q",c.c_void_p)]
h=w.HANDLE(); o=O(); r=a.LsaOpenPolicy(None,c.byref(o),1,c.byref(h)); print("LsaOpenPolicy",hex(r&0xffffffff))
if not r:
    for what in (3,5,12):
        p=c.c_void_p(); r=a.LsaQueryInformationPolicy(h,what,c.byref(p)); print(" policy",what,hex(r&0xffffffff),not r and c.wstring_at(c.cast(p,c.POINTER(c.c_void_p))[1],c.cast(p,c.POINTER(c.c_ushort))[0]//2))
p=c.c_void_p(); e=w.DWORD(); print("NetGetJoinInformation",n.NetGetJoinInformation(None,c.byref(p),c.byref(e)),p.value and c.wstring_at(p.value)); g=w.DWORD(); print("NetUserEnum",n.NetUserEnum(None,0,2,c.byref(p),-1,c.byref(g),c.byref(e),None),"NetWkstaGetInfo",n.NetWkstaGetInfo(None,100,c.byref(p)))
