// Loads each of Windows' own libraries, as programs do when they start. Behind a wall that closes too much, some say "initialization failed", and with them every program that
// needs them. Run with and without the wall: what fails in both has other reasons. Only for tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class Libraries {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string name, IntPtr none, int how);
    [DllImport("kernel32.dll")] static extern int SetErrorMode(int how);
    /// Some at a time in a program of their own, as a few end the program that loads them, or wait for something
    public static int Run(string[] a) {
        SetErrorMode(0x8003); var me = Process.GetCurrentProcess();
        if (a.Length > 1) { foreach (string n in a[1].Split('|')) { Console.WriteLine("+" + n); Console.Out.Flush(); if (LoadLibraryEx(n, IntPtr.Zero, 0x800) == IntPtr.Zero) Console.WriteLine("-" + n + " " + Marshal.GetLastWin32Error()); } Console.WriteLine("."); Console.Out.Flush(); me.Kill(); return 0; }
        var all = Directory.GetFiles(Environment.SystemDirectory, "*.dll").Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(); var said = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); var clock = Stopwatch.StartNew();
        Parallel.ForEach(Enumerable.Range(0, (all.Count + 24) / 25), new ParallelOptions { MaxDegreeOfParallelism = 6 }, i => {
            var left = all.Skip(i * 25).Take(25).ToList(); while (left.Count > 0 && clock.ElapsedMilliseconds < 80000) {
                var p = new Process { StartInfo = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "dlls \"" + string.Join("|", left) + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true } }; var o = new List<string>(); p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (o) o.Add(e.Data); };
                p.Start(); p.BeginOutputReadLine(); if (!p.WaitForExit(12000)) try { p.Kill(); } catch (Exception) { } p.WaitForExit(2000); List<string> got; lock (o) got = o.ToList();
                foreach (string l in got.Where(l => l.StartsWith("-"))) lock (said) said[l.Substring(1).Split(' ')[0]] = l.Split(' ').Last(); if (got.Contains(".")) break;
                string last = got.LastOrDefault(l => l.StartsWith("+")); if (last == null) { lock (said) said[left[0]] = "did not start"; break; } last = last.Substring(1); lock (said) if (!said.ContainsKey(last)) said[last] = "ended or stood still"; left = left.Skip(left.IndexOf(last) + 1).ToList();
            } });
        Console.WriteLine("libraries: " + all.Count + ", " + said.Count + " could not be loaded, after " + clock.ElapsedMilliseconds / 1000 + " s"); Console.WriteLine("made for another kind of processor: " + said.Count(x => x.Value == "193")); foreach (var x in said.Where(x => x.Value != "193")) Console.WriteLine("library " + x.Key + " " + x.Value); return 0;
    }
}
