import sys, xml.etree.ElementTree as E
names, pids, waiting, out = {}, set(), {}, {}
n = 0
for _, e in E.iterparse(sys.argv[1]):
    if not e.tag.endswith("}Event") and e.tag != "Event": continue
    ns = e.tag[:-5]; n += 1
    s = e.find(ns + "System"); prov = s.find(ns + "Provider").get("Name") or ""; i = int(s.find(ns + "EventID").text); pid = int(s.find(ns + "Execution").get("ProcessID"))
    d = {x.get("Name"): (x.text or "").strip() for x in e.iter(ns + "Data")}
    if prov.endswith("Kernel-Process") and i == 1:
        names[int(d.get("ProcessID", "0"), 0)] = d.get("ImageName", ""); 0 and print("start", d.get("ImageName", "").split("\\")[-1], d.get("ProcessID"), "by", d.get("ParentProcessID"), names.get(int(d.get("ParentProcessID", "0"), 0), "?").split("\\")[-1], "session", d.get("SessionID"), d.get("CreateTime"), {k: v for k, v in d.items() if "Token" in k or "Label" in k or "Package" in k})
    elif prov.endswith("Kernel-Registry") and i in (1, 2):
        try: st = int(d.get("Status", "0"), 0) & 0xffffffff
        except ValueError: st = 0
        if st in (0xC0000022, 0xC0000061): out.setdefault((pid, "key", (d.get("BaseName") or d.get("BaseObject", "")) + " | " + d.get("RelativeName", "")), 0); out[(pid, "key", (d.get("BaseName") or d.get("BaseObject", "")) + " | " + d.get("RelativeName", ""))] += 1
    elif prov.endswith("Kernel-File"):
        if i in (12, 30): waiting[(d.get("Irp"))] = (pid, d.get("FileName", ""))
        elif i == 24 and d.get("Irp") in waiting:
            p, f = waiting.pop(d["Irp"]); st = int(d.get("Status", "0"), 0) & 0xffffffff
            if st >= 0xC0000000: f += " %x" % st; out[(p, "file", f)] = out.get((p, "file", f), 0) + 1
    e.clear()
print(n, "events;", {k: v.split("\\")[-1] for k, v in names.items()})
for (p, k, w), c in out.items():
    if names.get(p, "").lower().endswith(tuple(sys.argv[2:])): print(p, k, c, w)
