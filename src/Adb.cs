using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MacroTouch
{
    // Talks to Android through BlueStacks' own, signed HD-Adb executable.
    // Every device command is pinned to an explicit emulator serial. There is
    // deliberately no fallback to an arbitrary adb.exe from PATH.
    public partial class Adb
    {
        public string ExePath { get; private set; }
        public string Serial { get; private set; }
        public string LastError { get; private set; }
        public int LastActionMs { get; private set; }
        public static string LastLocateError { get; private set; }

        private const int MaxTextChars = 1024 * 1024;
        private const int MaxErrorChars = 64 * 1024;
        private const int MaxBinaryBytes = 64 * 1024 * 1024;
        private const int MaxCommandTimeoutMs = 120000;

        private readonly object _gate = new object();
        private readonly object _shellGate = new object();
        private Process _shell;
        private StreamWriter _stdin;
        private BlockingCollection<string> _lines;
        private BlockingCollection<string> _errorLines;
        private int _closeGeneration;
        private volatile bool _disposed;
        internal int CancellationGeneration { get { return Volatile.Read(ref _closeGeneration); } }

        public Adb(string exePath)
        {
            string trusted;
            if (!TryTrustedAdb(exePath, out trusted))
                throw new ArgumentException("HD-Adb.exe não pertence a uma instalação confiável do BlueStacks.", "exePath");
            ExePath = trusted;
            Serial = "";
        }

        // Prefer the installation that owns a running, signed HD-Player. The
        // registry and Program Files are safe fallbacks for a closed player.
        public static string Locate()
        {
            LastLocateError = null;
            LastLocateReason = null;
            var dirs = new List<string>();
            AddRunningPlayerDirectories(dirs);
            AddRegistryDirectories(dirs);
            AddProgramFilesDirectories(dirs, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddProgramFilesDirectories(dirs, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

            foreach (var dir in dirs)
            {
                string trusted;
                if (TryTrustedAdb(Path.Combine(dir, "HD-Adb.exe"), out trusted)) return trusted;
            }
            LastLocateError = "Nenhum HD-Adb.exe assinado e associado ao BlueStacks foi encontrado.";
            LastLocateReason = ExplainMissing(dirs);
            return null;
        }

        // Why no HD-Adb.exe was used when one exists, in words; null when none
        // exists where the app looks. "BlueStacks não encontrado" alone made a
        // BlueStacks whose publisher got a new name look like one that is not
        // installed at all.
        public static string LastLocateReason { get; private set; }

        internal static string ExplainMissing(IEnumerable<string> dirs)
        {
            foreach (var dir in dirs)
            {
                string adb;
                try { adb = Path.GetFullPath(Path.Combine(dir, "HD-Adb.exe")); }
                catch { continue; }
                if (!File.Exists(adb)) continue;
                string where = Path.GetDirectoryName(adb);
                if (!VerifyAuthenticode(adb))
                    return "O HD-Adb.exe em " + where + " não tem assinatura digital válida (arquivo alterado, ou mexido pelo antivírus). Reinstale o BlueStacks.";
                if (!IsKnownBlueStacksPublisher(adb))
                    return "O HD-Adb.exe em " + where + " é assinado por \"" + PublisherName(adb) +
                           "\", que esta versão do MacroTouch não conhece como BlueStacks (pode ser uma versão nova dele).";
                if (!IsTrustedBlueStacksPlayer(Path.Combine(where, "HD-Player.exe")))
                    return "O HD-Player.exe ao lado do HD-Adb.exe (em " + where + ") não passou na conferência de assinatura. Reinstale o BlueStacks.";
            }
            return null;
        }

        internal static string PublisherName(string path)
        {
            try
            {
                using (var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                    return certificate.GetNameInfo(X509NameType.SimpleName, false) ?? "";
            }
            catch { return ""; }
        }

        private static void AddProgramFilesDirectories(List<string> dirs, string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            AddUnique(dirs, Path.Combine(root, "BlueStacks_nxt"));
            AddUnique(dirs, Path.Combine(root, "BlueStacks_msi2"));
            AddUnique(dirs, Path.Combine(root, "BlueStacks"));
        }

        private static void AddRunningPlayerDirectories(List<string> dirs)
        {
            Process[] all;
            try { all = Process.GetProcessesByName("HD-Player"); }
            catch { return; }
            foreach (var process in all)
            {
                try
                {
                    var exe = Native.ExePathOfProcess((uint)process.Id);
                    if (IsTrustedBlueStacksPlayer(exe)) AddUnique(dirs, Path.GetDirectoryName(exe));
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
        }

        private static void AddRegistryDirectories(List<string> dirs)
        {
            string[] keys =
            {
                @"SOFTWARE\BlueStacks_nxt", @"SOFTWARE\WOW6432Node\BlueStacks_nxt",
                @"SOFTWARE\BlueStacks_msi2", @"SOFTWARE\BlueStacks"
            };
            foreach (var key in keys)
            {
                try
                {
                    using (var registryKey = Registry.LocalMachine.OpenSubKey(key))
                        if (registryKey != null) AddUnique(dirs, registryKey.GetValue("InstallDir") as string);
                }
                catch { }
            }
        }

        private static void AddUnique(List<string> dirs, string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                var full = Path.GetFullPath(dir.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!IsLocalDrivePath(full)) return;
                foreach (var old in dirs)
                    if (string.Equals(old, full, StringComparison.OrdinalIgnoreCase)) return;
                dirs.Add(full);
            }
            catch { }
        }

        private static readonly object TrustGate = new object();
        private static readonly Dictionary<string, bool> TrustCache =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public static bool IsTrustedBlueStacksPlayer(string path)
        {
            return IsTrustedSignedBlueStacksFile(path, "HD-Player.exe");
        }

        private static bool TryTrustedAdb(string path, out string trusted)
        {
            trusted = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return false;
                var full = Path.GetFullPath(path);
                if (!IsLocalDrivePath(full) ||
                    !string.Equals(Path.GetFileName(full), "HD-Adb.exe", StringComparison.OrdinalIgnoreCase) ||
                    !IsTrustedSignedBlueStacksFile(full, "HD-Adb.exe")) return false;
                var player = Path.Combine(Path.GetDirectoryName(full), "HD-Player.exe");
                if (!IsTrustedBlueStacksPlayer(player)) return false;
                trusted = full;
                return true;
            }
            catch { return false; }
        }

        private static bool IsTrustedSignedBlueStacksFile(string path, string expectedName)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full;
            try
            {
                full = Path.GetFullPath(path);
                if (!IsLocalDrivePath(full) || !File.Exists(full) ||
                    !string.Equals(Path.GetFileName(full), expectedName, StringComparison.OrdinalIgnoreCase)) return false;
            }
            catch { return false; }

            lock (TrustGate)
            {
                bool cached;
                if (TrustCache.TryGetValue(full, out cached)) return cached;
            }
            bool ok = VerifyAuthenticode(full) && IsKnownBlueStacksPublisher(full);
            lock (TrustGate) TrustCache[full] = ok;
            return ok;
        }

        private static bool IsLocalDrivePath(string path)
        {
            return !string.IsNullOrEmpty(path) && path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' &&
                   (path[2] == Path.DirectorySeparatorChar || path[2] == Path.AltDirectorySeparatorChar) &&
                   !path.StartsWith(@"\\", StringComparison.Ordinal) && path.IndexOf(':', 2) < 0;
        }

        private static bool IsKnownBlueStacksPublisher(string path)
        {
            try
            {
                using (var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                {
                    // A substring such as "bluestack" is not an identity: any
                    // otherwise trusted publisher could put that word in its
                    // company name.  Match the certificate's CN and O as an
                    // exact, known legal identity.  Thumbprints are deliberately
                    // not pinned because normal certificate renewal changes
                    // them (the Authenticode chain is verified just above).
                    var commonName = certificate.GetNameInfo(X509NameType.SimpleName, false) ?? "";
                    var organization = SubjectAttribute(certificate.SubjectName, "O");
                    return KnownPublisher(commonName, organization);
                }
            }
            catch { return false; }
        }

        private static bool KnownPublisher(string commonName, string organization)
        {
            commonName = (commonName ?? "").Trim();
            organization = (organization ?? "").Trim();
            if (!string.Equals(commonName, organization, StringComparison.OrdinalIgnoreCase)) return false;

            // Current BlueStacks 5 releases use the first identity.  The
            // second is the exact legal identity used by older BlueStacks
            // releases. Some older certificates spell that same registered
            // company without punctuation, so that exact historical spelling
            // is listed separately; comparison remains non-fuzzy.
            return string.Equals(commonName, "Now.gg, INC", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(commonName, "BlueStack Systems, Inc.", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(commonName, "BlueStack Systems Inc.", StringComparison.OrdinalIgnoreCase);
        }

        private static string SubjectAttribute(X500DistinguishedName subject, string attribute)
        {
            if (subject == null || string.IsNullOrEmpty(attribute)) return "";
            try
            {
                var decoded = subject.Decode(X500DistinguishedNameFlags.UseNewLines);
                foreach (var raw in decoded.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.Trim();
                    int equals = line.IndexOf('=');
                    if (equals <= 0 || !string.Equals(line.Substring(0, equals).Trim(), attribute,
                                                       StringComparison.OrdinalIgnoreCase)) continue;
                    var value = line.Substring(equals + 1).Trim();
                    if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                        value = value.Substring(1, value.Length - 2).Replace("\"\"", "\"");
                    return value;
                }
            }
            catch { }
            return "";
        }

        // WinVerifyTrust checks both the Authenticode digest and its chain.
        // Cache-only lookup avoids a network pause merely for starting the app.
        private static bool VerifyAuthenticode(string path)
        {
            IntPtr filePath = IntPtr.Zero, fileInfoPointer = IntPtr.Zero, dataPointer = IntPtr.Zero;
            try
            {
                filePath = Marshal.StringToCoTaskMemUni(path);
                var fileInfo = new WINTRUST_FILE_INFO
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                    pcwszFilePath = filePath,
                    hFile = IntPtr.Zero,
                    pgKnownSubject = IntPtr.Zero
                };
                fileInfoPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
                Marshal.StructureToPtr(fileInfo, fileInfoPointer, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = 2,          // WTD_UI_NONE
                    fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                    dwUnionChoice = 1,       // WTD_CHOICE_FILE
                    pFile = fileInfoPointer,
                    dwStateAction = 0,
                    dwProvFlags = 0x1010,    // no revocation + cache-only URL retrieval
                    dwUIContext = 0
                };
                dataPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(WINTRUST_DATA)));
                Marshal.StructureToPtr(data, dataPointer, false);
                var action = WintrustActionGenericVerifyV2;
                return WinVerifyTrust(new IntPtr(-1), ref action, dataPointer) == 0;
            }
            catch { return false; }
            finally
            {
                if (dataPointer != IntPtr.Zero) Marshal.FreeCoTaskMem(dataPointer);
                if (fileInfoPointer != IntPtr.Zero) Marshal.FreeCoTaskMem(fileInfoPointer);
                if (filePath != IntPtr.Zero) Marshal.FreeCoTaskMem(filePath);
            }
        }

        // Returns only eligible emulator serials. A physical USB device is
        // never silently selected even when it is the sole adb device.
        public string[] ListEmulatorSerials()
        {
            lock (_gate) return EnumerateEmulatorSerialsUnsafe().ToArray();
        }

        public bool SelectSerial(string serial)
        {
            lock (_gate)
            {
                if (!IsSafeSerial(serial))
                {
                    SetError("Serial ADB inválido ou não reconhecido como emulador local.");
                    return false;
                }
                var available = EnumerateEmulatorSerialsUnsafe();
                int found = -1;
                for (int i = 0; i < available.Count; i++)
                    if (string.Equals(available[i], serial, StringComparison.Ordinal)) { found = i; break; }
                if (found < 0)
                {
                    SetError("O emulador escolhido não está disponível no ADB.");
                    return false;
                }
                if (!string.Equals(Serial, serial, StringComparison.Ordinal)) CloseShellUnsafe();
                Serial = serial;
                _serialPort = _lastPorts[found];
                ClearError();
                return true;
            }
        }

        public bool HasDevice()
        {
            if (_disposed) return false;
            lock (_gate) return EnsureSerialUnsafe();
        }

        // Which BlueStacks instance the commands go to (Emulator.Aim): the
        // port its Android listens on, and the player that shows it. Port 0:
        // whichever is the only one, as before; -1: several are open and the
        // one wanted cannot be told apart (refused, never guessed). With two
        // instances open, the device and the window were chosen apart: taps
        // could go to one while the other was the one recorded and shown.
        private int _aimPort;
        private int _aimPid;
        internal int AimPort { get { return _pinned ? _pinPort : Volatile.Read(ref _aimPort); } }
        internal int AimPid { get { return _pinned ? _pinPid : Volatile.Read(ref _aimPid); } }

        // A run keeps the instance it started on: pinned to it (port and
        // player) until it ends, whatever a check or a look at the emulator
        // aims at meanwhile. A check queued before the run started aimed
        // after it, and the taps moved to the instance then in front. Set on
        // the window's thread without the lock (a command can hold it for
        // seconds); the ports are written before the flag that publishes them.
        private volatile bool _pinned;
        private volatile int _pinPort, _pinPid;

        internal void Pin(int port, int pid)
        {
            _pinPort = port;
            _pinPid = pid;
            _pinned = true;
        }

        internal void Unpin() { _pinned = false; }

        internal bool Pinned { get { return _pinned; } }

        // The instance the commands go to now: the pinned one during a run.
        private int AimNow { get { return _pinned ? _pinPort : _aimPort; } }

        // Which listed device (by its port) the commands go to: with an
        // instance aimed at, that instance's and no other, even when another
        // is the only one listed (that one was used, whatever window was
        // shown); with none, the only one. -1: none yet; -2: several and no
        // way to choose (refused).
        internal static int ChooseDevice(IList<int> ports, int aimPort)
        {
            if (aimPort < 0) return -2;
            if (aimPort > 0) return ports.IndexOf(aimPort);
            if (ports.Count == 1) return 0;
            return ports.Count > 1 ? -2 : -1;
        }

        internal void AimAt(int port, int pid)
        {
            lock (_gate)
            {
                if (_pinned) return;   // a run keeps its instance
                if (port == _aimPort && pid == _aimPid) return;
                bool other = port != _aimPort;
                _aimPort = port;
                _aimPid = pid;
                // Another aim: the serial and shell are found again for it.
                // From one instance to "the only one" too: the device of the
                // one aimed at before was kept, the hidden instance's, while
                // the window mapped was the one left on screen.
                if (other && !string.IsNullOrEmpty(Serial) && _serialPort != port) { CloseShellUnsafe(); Serial = ""; }
            }
        }

        // The Android size of the instance aimed at, and the player it was read
        // for, under one lock: a check aiming elsewhere in between paired one
        // instance's window with another's size (the editor's map then
        // scaled every drag wrong).
        internal bool TryGetScreenSizeOf(out int width, out int height, out int pid)
        {
            lock (_gate)
            {
                pid = AimPid;
                return TryGetScreenSize(out width, out height);
            }
        }

        private bool EnsureSerialUnsafe()
        {
            int aim = AimNow;
            if (aim < 0) { SetProblem(ProblemMany); return false; }
            if (!string.IsNullOrEmpty(Serial))
            {
                var state = ExecuteTextRaw(TargetArgs(Serial, "get-state"), 5000);
                // The port can change hands while the serial stays (BlueStacks
                // closed, another emulator took the port): ask its owner again.
                if (state.Success && state.Stdout.Trim() == "device" &&
                    PortOwnedBy(_serialPort, InstallDir) != false &&
                    (aim == 0 || aim == _serialPort)) { ClearError(); return true; }
                CloseShellUnsafe();
                Serial = "";
            }

            var devices = EnumerateEmulatorSerialsUnsafe();
            if (aim > 0)
            {
                // The instance in front: its own port, connected when the adb
                // server does not list it at all (5556 and the like). Listed
                // offline or refused, `adb connect` does not help ("already
                // connected" then held the lock for seconds on every check),
                // and with the ADB option off the port never answers.
                int at = ChooseDevice(_lastPorts, aim);
                if (at < 0 && !_lastOfflinePorts.Contains(aim) && !_lastRefusedPorts.Contains(aim) && ConnectPortUnsafe(aim))
                {
                    // A fresh connection is listed "offline" for a moment
                    // (seen live: the next check found it). Off the window's
                    // thread, as every ADB call.
                    for (int tries = 0; tries < 7 && at < 0; tries++)
                    {
                        if (tries > 0) Thread.Sleep(300);
                        devices = EnumerateEmulatorSerialsUnsafe();
                        at = ChooseDevice(_lastPorts, aim);
                    }
                }
                if (at >= 0)
                {
                    Serial = devices[at];
                    _serialPort = aim;
                    ClearError();
                    return true;
                }
                // Why this one is not there, as for a single instance: the
                // option off, Android still opening, or the connection refused.
                if (_lastOfflinePorts.Contains(aim))
                {
                    bool? access = ReadAdbAccessFlag(ExePath);
                    SetProblem(access == false ? ProblemOff : access == true ? ProblemStarting : ProblemStartingOrOff);
                }
                else if (_lastRefusedPorts.Contains(aim)) SetProblem(ProblemRefused);
                else if (devices.Count > 0 || string.IsNullOrEmpty(LastError)) SetProblem(ProblemWaiting);
                return false;
            }
            if (ShouldTryConnect(devices.Count, _lastUnreachable, _lastAdbOption) && TryConnectConfiguredPortsUnsafe())
                devices = EnumerateEmulatorSerialsUnsafe();
            int only = ChooseDevice(_lastPorts, 0);
            if (only >= 0)
            {
                Serial = devices[only];
                _serialPort = _lastPorts[only];
                ClearError();
                return true;
            }
            if (only == -2)
                SetProblem(ProblemMany);
            else if (string.IsNullOrEmpty(LastError))
                SetProblem(ProblemNoDevice);
            return false;
        }

        // One serial per BlueStacks instance. The same Android is commonly
        // listed under two spellings: `emulator-N`, the transport the adb
        // server finds by itself (its adb port is N+1), and `127.0.0.1:P`,
        // present only after someone ran `adb connect`. BlueStacks 5 shows up
        // as `emulator-5554` alone, so rejecting that spelling made the whole
        // emulator mode report "no device" with ADB working. Identity is the
        // port this BlueStacks installation declares, not the spelling.
        private List<string> EnumerateEmulatorSerialsUnsafe()
        {
            var result = new List<string>();
            var knownPorts = ReadBlueStacksAdbPorts(ExePath);
            _lastPorts = new List<int>();
            _lastOfflinePorts = new List<int>();
            _lastRefusedPorts = new List<int>();
            _lastUnreachable = 0;
            _lastAdbOption = null;
            ServerDetail = null;
            var run = ExecuteTextRaw("devices -l", 5000);
            if (!run.Success)
            {
                string detail;
                SetProblem(ServerProblem(run.Stderr, run.TimedOut, run.Failure, run.ExitCode, out detail));
                ServerDetail = detail;
                return result;
            }
            bool playerRunning = AnyTrustedPlayerRunning(ExePath);
            var install = InstallDir;
            Func<int, bool?> owner = delegate(int p) { return PortOwnedBy(p, install); };
            var chosenPorts = _lastPorts;
            int offline = 0, unauthorized = 0;
            foreach (var raw in run.Stdout.Split('\n'))
            {
                var line = raw.Trim();
                var match = Regex.Match(line, @"^(\S+)\s+(\S+)(?:\s+(.*))?$");
                if (!match.Success || line.StartsWith("List of", StringComparison.Ordinal)) continue;
                var serial = match.Groups[1].Value;
                var state = match.Groups[2].Value;
                var details = match.Groups[3].Value;
                int port;
                if (!IsSafeSerial(serial) || !AcceptEmulatorSerial(serial, details, knownPorts, playerRunning, owner, out port)) continue;
                if (state == "offline") { offline++; _lastOfflinePorts.Add(port); continue; }
                if (state == "unauthorized") { unauthorized++; _lastRefusedPorts.Add(port); continue; }
                if (state != "device") continue;
                int at = chosenPorts.IndexOf(port);
                if (at < 0) { chosenPorts.Add(port); result.Add(serial); }
                // Same instance twice: keep the server's own transport, which
                // needs no `adb connect` and survives the ADB toggle's quirks.
                else if (serial.StartsWith("emulator-", StringComparison.Ordinal)) result[at] = serial;
            }
            _lastUnreachable = offline + unauthorized;
            if (result.Count == 0)
            {
                // With the ADB option off, BlueStacks 5 lists its Android as
                // "offline" forever, which looks exactly like a slow start.
                // The option itself is in its configuration file, so the two
                // cases get different, accurate instructions. When the file
                // cannot be read, the slow start also mentions the option.
                bool? access = ReadAdbAccessFlag(ExePath);
                _lastAdbOption = access;
                if (access == false) SetProblem(ProblemOff);
                else if (offline > 0) SetProblem(access == true ? ProblemStarting : ProblemStartingOrOff);
                else if (unauthorized > 0) SetProblem(ProblemRefused);
                else SetProblem(ProblemWaiting);
            }
            return result;
        }

        // Set by every enumeration: the port of each serial it returned (same
        // order), how many BlueStacks devices were listed but unusable
        // (offline or refused), and the ADB option when it was read.
        private List<int> _lastPorts = new List<int>();
        private List<int> _lastOfflinePorts = new List<int>(), _lastRefusedPorts = new List<int>();   // listed but unusable, by port
        private int _lastUnreachable;
        private bool? _lastAdbOption;
        private int _serialPort;

        private string InstallDir
        {
            get
            {
                try { return Path.GetDirectoryName(Path.GetFullPath(ExePath)); }
                catch { return null; }
            }
        }

        // One `adb devices` line: a serial this installation's BlueStacks may
        // own (LooksLikeLocalEmulator), unless the program listening on its
        // port is known to be another one. Spelling and port prove nothing on
        // their own: another emulator can take 5555 and push BlueStacks to
        // 5556, and emulator-5554 is then that other emulator.
        internal static bool AcceptEmulatorSerial(string serial, string details, HashSet<int> knownPorts,
                                                  bool playerRunning, Func<int, bool?> portOwner, out int port)
        {
            if (!LooksLikeLocalEmulator(serial, details, knownPorts, playerRunning, out port)) return false;
            return portOwner == null || portOwner(port) != false;
        }

        // Whether the program listening on a local port belongs to the
        // BlueStacks installation in `installDir`: true, false (another
        // program), or null when that cannot be told (nobody listening, the
        // table unreadable, a process that may not be asked). Only a known
        // other program refuses a device; not knowing keeps the port rule.
        internal static bool? PortOwnedBy(int port, string installDir)
        {
            uint pid;
            if (port <= 0 || string.IsNullOrEmpty(installDir) || !Native.TryTcpListenerPid(port, out pid)) return null;
            var exe = Native.ExePathOfProcess(pid);
            if (string.IsNullOrEmpty(exe)) return null;
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(exe));
                var install = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return string.Equals(dir, install, StringComparison.OrdinalIgnoreCase) ||
                       dir.StartsWith(install + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return null; }
        }

        // `adb connect` only reaches an instance nobody has listed yet (one on
        // a port the adb server does not scan). A device already listed
        // offline or refused is not helped by it, and with the ADB option off
        // the port accepts and never answers, holding the lock for the whole
        // timeout on every check.
        internal static bool ShouldTryConnect(int devices, int unreachable, bool? adbOption)
        {
            return devices == 0 && unreachable == 0 && adbOption != false;
        }

        // Each device problem as {status headline, pause headline, sentence}.
        // The headlines are one line of the big status font and the sentence
        // two lines of the info text; the tests hold every one of them to
        // that, since a cut instruction ("...e ligue "Android Debug…") helps
        // nobody.
        internal static readonly string[] ProblemOff = { "ADB desligado no BlueStacks", "Pausado: ADB desligado",
            "O ADB está desligado. No BlueStacks, abra Configurações > Avançado e ligue \"Android Debug Bridge (ADB)\"." };
        internal static readonly string[] ProblemStarting = { "BlueStacks iniciando...", "Pausado: BlueStacks iniciando...",
            "O Android do BlueStacks ainda está iniciando. Aguarde a tela inicial aparecer e tente de novo." };
        // Same look, but the configuration could not be read, so an ADB
        // option left off cannot be ruled out (it also lists "offline").
        internal static readonly string[] ProblemStartingOrOff = { "BlueStacks iniciando...", "Pausado: BlueStacks iniciando...",
            "O Android do BlueStacks ainda está abrindo. Se não passar disso, ligue o ADB em Configurações > Avançado." };
        internal static readonly string[] ProblemRefused = { "ADB recusado pelo BlueStacks", "Pausado: ADB recusado",
            "O BlueStacks recusou a conexão ADB. Em Configurações > Avançado, desligue e ligue de novo o ADB." };
        internal static readonly string[] ProblemWaiting = { "Aguardando o BlueStacks", "Pausado: aguardando o ADB",
            "O BlueStacks ainda não apareceu no ADB. Espere o Android terminar de abrir." };
        internal static readonly string[] ProblemNoDevice = { "Aguardando o BlueStacks", "Pausado: aguardando o ADB",
            "Nenhum dispositivo BlueStacks apareceu no ADB." };
        internal static readonly string[] ProblemMany = { "Mais de uma instância aberta", "Pausado: várias instâncias",
            "Há mais de uma instância do BlueStacks aberta; feche as extras e tente novamente." };
        // The ADB server itself failed (the list of devices could not be
        // read): the chip said "Aguardando o BlueStacks" forever, with the
        // reason, in English, only in its tooltip.
        internal static readonly string[] ProblemPort = { "Porta do ADB ocupada", "Pausado: porta do ADB ocupada",
            "A porta 5037, que o ADB usa, está ocupada ou reservada pelo Windows. Reinicie o PC." };
        internal static readonly string[] ProblemServer = { "ADB com erro", "Pausado: ADB com erro",
            "O ADB não conseguiu listar o BlueStacks. Feche e abra o BlueStacks; se continuar, reinicie o PC." };
        internal static readonly string[][] Problems =
            { ProblemOff, ProblemStarting, ProblemStartingOrOff, ProblemRefused, ProblemWaiting, ProblemNoDevice, ProblemMany,
              ProblemPort, ProblemServer };

        // The ADB server's own words when it failed, for the chip's tooltip.
        public string ServerDetail { get; private set; }

        // BlueStacks writes bluestacks.conf while it starts. Read so it still
        // can: a read that only shared reading could make its write fail.
        private static StreamReader OpenShared(string path)
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(stream, Encoding.UTF8, true);
        }

        // Why "adb devices" failed, and the ADB's own words for the chip's
        // tooltip, which say first when the wait ran out: a first start slower
        // than the wait (an antivirus scanning HD-Adb.exe) had only printed
        // "starting now at tcp:5037" by then, and read as a port conflict.
        internal static string[] ServerProblem(string stderr, bool timedOut, string failure, int exitCode, out string detail)
        {
            string said = string.IsNullOrWhiteSpace(stderr) ? "" : stderr.Trim();
            detail = timedOut ? "tempo limite excedido" + (said.Length > 0 ? ": " + said : "")
                   : said.Length > 0 ? said : (failure ?? "código " + exitCode);
            if (detail.Length > 300) detail = detail.Substring(0, 300) + "…";
            return IsPortProblem(said) ? ProblemPort : ProblemServer;
        }

        // Only the ADB's own words for a port it could not take. "5037" alone
        // is no sign: "starting now at tcp:5037" opens every start of the
        // server, and the chip said "Porta do ADB ocupada" for a server that
        // was only slow or had died of something else.
        internal static bool IsPortProblem(string serverText)
        {
            var s = serverText ?? "";
            return s.IndexOf("cannot bind", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   s.IndexOf("smartsocket", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   s.IndexOf("(10048)", StringComparison.Ordinal) >= 0 ||   // WSAEADDRINUSE: another program has it
                   s.IndexOf("(10013)", StringComparison.Ordinal) >= 0;     // WSAEACCES: reserved by Windows
        }

        // Status headline of the current problem (null: none, LastError
        // alone explains it), and the headline for a paused macro.
        public string DeviceProblem { get; private set; }
        public string DeviceProblemPause { get; private set; }

        // Whether a headline is one of these: BlueStacks open, and its ADB not answering.
        internal static bool IsDeviceProblem(string headline)
        {
            foreach (var p in new[] { ProblemOff, ProblemStarting, ProblemStartingOrOff, ProblemRefused, ProblemWaiting, ProblemNoDevice, ProblemMany, ProblemPort, ProblemServer })
                if (p[0] == headline) return true;
            return false;
        }

        private void SetProblem(string[] problem)
        {
            SetError(problem[2]);
            DeviceProblem = problem[0];
            DeviceProblemPause = problem[1];
        }

        // bst.enable_adb_access from this installation's configuration:
        // true/false when the file says so, null when it cannot be read.
        internal static bool? ReadAdbAccessFlag(string adbExePath)
        {
            var path = BlueStacksConfigForAdb(adbExePath);
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > 4 * 1024 * 1024) return null;
                using (var reader = OpenShared(path))
                    return ParseAdbAccessFlag(reader);
            }
            catch { }
            return null;
        }

        // The ADB option as bluestacks.conf writes it: bst.enable_adb_access="1".
        internal static bool? ParseAdbAccessFlag(TextReader reader)
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var match = Regex.Match(line, @"^bst\.enable_adb_access=""(\d)""$", RegexOptions.CultureInvariant);
                if (match.Success) return match.Groups[1].Value != "0";
            }
            return null;
        }

        // BlueStacks listens on the port written in its configuration, but the
        // adb server only finds emulators by itself on its own odd ports (5555,
        // 5557...). When 5555 is taken (a crashed session, another emulator, a
        // second instance), BlueStacks moves to 5556 and stays invisible until
        // someone runs `adb connect`. This does it, at most every few seconds,
        // and only while BlueStacks is running.
        private DateTime _lastConnectAttempt = DateTime.MinValue;

        private bool TryConnectConfiguredPortsUnsafe()
        {
            if ((DateTime.UtcNow - _lastConnectAttempt).TotalSeconds < 5) return false;
            _lastConnectAttempt = DateTime.UtcNow;
            if (!AnyTrustedPlayerRunning(ExePath)) return false;
            var keepError = LastError;
            var keepProblem = DeviceProblem;
            var keepPause = DeviceProblemPause;
            bool any = false;
            var install = InstallDir;
            foreach (var port in ReadConnectPorts(ExePath))
            {
                // Never open a transport to a port another program owns.
                if (PortOwnedBy(port, install) == false) continue;
                var run = ExecuteTextRaw("connect 127.0.0.1:" + port, 3000);
                var text = run.Stdout + " " + run.Stderr;
                if (run.Success && text.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    text.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) < 0 &&
                    text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0) any = true;
            }
            // A failed attempt must not replace the explanation of why no
            // device was found (the ADB option, a slow start...).
            if (!any) { LastError = keepError; DeviceProblem = keepProblem; DeviceProblemPause = keepPause; }
            return any;
        }

        // `adb connect` to one instance's port (the one in front), at most
        // every few seconds per port, never to a port another program owns.
        private readonly Dictionary<int, DateTime> _lastPortConnect = new Dictionary<int, DateTime>();

        private bool ConnectPortUnsafe(int port)
        {
            DateTime last;
            if (_lastPortConnect.TryGetValue(port, out last) && (DateTime.UtcNow - last).TotalSeconds < 5) return false;
            _lastPortConnect[port] = DateTime.UtcNow;
            if (!AnyTrustedPlayerRunning(ExePath) || PortOwnedBy(port, InstallDir) == false) return false;
            var run = ExecuteTextRaw("connect 127.0.0.1:" + port, 3000);
            return FreshConnection(run.Success, run.Stdout + " " + run.Stderr);
        }

        // A connection just made: "connected to". Not "already connected to"
        // (the server has it; if it is not listed as a device, waiting for it
        // to appear is waiting for nothing), nor a refusal or a failure.
        internal static bool FreshConnection(bool success, string text)
        {
            text = text ?? "";
            return success && text.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   text.IndexOf("already", StringComparison.OrdinalIgnoreCase) < 0 &&
                   text.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) < 0 &&
                   text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0;
        }

        // One BlueStacks instance as its configuration describes it: the name
        // its window carries (display_name) and the port its Android listens
        // on now (status.adb_port, written when it starts), else the one set.
        internal sealed class Instance
        {
            public string Name = "";
            public string Display = "";
            public int Port;
        }

        internal static List<Instance> ReadInstances(string adbExePath)
        {
            var path = BlueStacksConfigForAdb(adbExePath);
            if (string.IsNullOrEmpty(path)) return new List<Instance>();
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > 4 * 1024 * 1024 ||
                    (info.Attributes & FileAttributes.ReparsePoint) != 0) return new List<Instance>();
                using (var reader = OpenShared(path)) return ParseInstances(reader);
            }
            catch { return new List<Instance>(); }
        }

        internal static List<Instance> ParseInstances(TextReader reader)
        {
            var byName = new Dictionary<string, Instance>(StringComparer.Ordinal);
            var status = new Dictionary<string, int>(StringComparer.Ordinal);
            var order = new List<string>();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var match = Regex.Match(line, @"^bst\.instance\.([A-Za-z0-9_\-]{1,64})\.(display_name|adb_port|status\.adb_port)=""(.*)""$",
                                        RegexOptions.CultureInvariant);
                if (!match.Success) continue;
                string name = match.Groups[1].Value, key = match.Groups[2].Value, value = match.Groups[3].Value;
                Instance it;
                if (!byName.TryGetValue(name, out it)) { it = new Instance { Name = name }; byName[name] = it; order.Add(name); }
                int port;
                if (key == "display_name") it.Display = value.Trim();
                else if (int.TryParse(value, out port) && port > 0 && port <= 65535)
                {
                    if (key == "status.adb_port") status[name] = port;
                    else it.Port = port;
                }
            }
            var list = new List<Instance>();
            foreach (var name in order)
            {
                var it = byName[name];
                int now;
                if (status.TryGetValue(name, out now)) it.Port = now;
                list.Add(it);
            }
            return list;
        }

        // A trusted HD-Player from the same installation as this HD-Adb.
        // `emulator-N` is only BlueStacks' when BlueStacks is running: with it
        // closed, another emulator could own the same port.
        // For the tests: whether this installation's player is open (null in
        // the app). Lets a stand-in ADB be asked to connect.
        internal static Func<bool> PlayerRunningForTests = null;

        private static bool AnyTrustedPlayerRunning(string adbExePath)
        {
            if (PlayerRunningForTests != null) return PlayerRunningForTests();
            string dir;
            try { dir = Path.GetDirectoryName(Path.GetFullPath(adbExePath)); }
            catch { return false; }
            Process[] all;
            try { all = Process.GetProcessesByName("HD-Player"); }
            catch { return false; }
            bool found = false;
            foreach (var process in all)
            {
                try
                {
                    if (!found)
                    {
                        var exe = Native.ExePathOfProcess((uint)process.Id);
                        found = !string.IsNullOrEmpty(exe) && SameDirectory(Path.GetDirectoryName(exe), dir) &&
                                IsTrustedBlueStacksPlayer(exe);
                    }
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
            return found;
        }

        private static bool IsSafeSerial(string serial)
        {
            return !string.IsNullOrEmpty(serial) &&
                   Regex.IsMatch(serial, @"^[A-Za-z0-9._:\-\[\]]{1,128}$", RegexOptions.CultureInvariant);
        }

        // BlueStacks' Android, under either spelling, on a port this exact
        // installation declares. `emulator-N` also requires the BlueStacks
        // player to be running: with it closed, an Android Studio emulator
        // could own the same port. `devices -l` text is only a negative USB
        // signal, never proof of identity.
        internal static bool LooksLikeLocalEmulator(string serial, string details, HashSet<int> knownPorts,
                                                   bool playerRunning, out int port)
        {
            var value = (serial ?? "").ToLowerInvariant();
            var extra = (details ?? "").ToLowerInvariant();
            port = 0;
            if (extra.Contains("usb:") || knownPorts == null) return false;
            if (TryLoopbackPort(value, out port)) return knownPorts.Contains(port);
            if (!playerRunning) return false;
            var match = Regex.Match(value, @"^emulator-(\d{1,5})$", RegexOptions.CultureInvariant);
            int console;
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out console) || console < 1 || console >= 65535)
                return false;
            port = console + 1;
            return knownPorts.Contains(port);
        }

        private static bool TryLoopbackPort(string serial, out int port)
        {
            port = 0;
            string prefix;
            if (serial.StartsWith("127.0.0.1:", StringComparison.Ordinal)) prefix = "127.0.0.1:";
            else if (serial.StartsWith("localhost:", StringComparison.Ordinal)) prefix = "localhost:";
            else if (serial.StartsWith("[::1]:", StringComparison.Ordinal)) prefix = "[::1]:";
            else if (serial.StartsWith("::1:", StringComparison.Ordinal)) prefix = "::1:";
            else return false;
            return int.TryParse(serial.Substring(prefix.Length), out port) && port > 0 && port <= 65535;
        }

        // BlueStacks 5 gives its first instance port 5555 and the next ones
        // 5565, 5575, ... When the configuration file cannot be read (a data
        // folder on another drive, a renamed edition), these defaults keep the
        // emulator usable instead of silently rejecting every device.
        internal static readonly int[] DefaultBlueStacksPorts = { 5555, 5565, 5575, 5585, 5595 };

        private static HashSet<int> ReadBlueStacksAdbPorts(string adbExePath)
        {
            var ports = ReadConfiguredAdbPorts(adbExePath);
            if (ports.Count == 0) foreach (var p in DefaultBlueStacksPorts) ports.Add(p);
            return ports;
        }

        // Where to `adb connect`: the ports the instances are listening on now
        // (status.adb_port, written by BlueStacks when it starts), else the
        // configured ones, else the defaults.
        private static List<int> ReadConnectPorts(string adbExePath)
        {
            var ports = ReadConfiguredAdbPorts(adbExePath, true);
            if (ports.Count == 0) ports = ReadConfiguredAdbPorts(adbExePath, false);
            if (ports.Count == 0) foreach (var p in DefaultBlueStacksPorts) ports.Add(p);
            return new List<int>(ports);
        }

        private static HashSet<int> ReadConfiguredAdbPorts(string adbExePath)
        {
            return ReadConfiguredAdbPorts(adbExePath, false);
        }

        private static HashSet<int> ReadConfiguredAdbPorts(string adbExePath, bool statusOnly)
        {
            var ports = new HashSet<int>();
            var path = BlueStacksConfigForAdb(adbExePath);
            if (string.IsNullOrEmpty(path)) return ports;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > 4 * 1024 * 1024 ||
                    (info.Attributes & FileAttributes.ReparsePoint) != 0) return ports;
                using (var reader = OpenShared(path))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var match = Regex.Match(line, statusOnly
                            ? @"^bst\.instance\..+\.status\.adb_port=""(\d{1,5})""$"
                            : @"^bst\.instance\..+\.(?:status\.)?adb_port=""(\d{1,5})""$",
                            RegexOptions.CultureInvariant);
                        int port;
                        if (match.Success && int.TryParse(match.Groups[1].Value, out port) &&
                            port > 0 && port <= 65535) ports.Add(port);
                    }
                }
            }
            catch { }
            return ports;
        }

        // Resolve the data/config directory through the registry entry whose
        // InstallDir is the directory that owns this exact HD-Adb.exe. This is
        // what prevents a stale port from another BlueStacks edition from
        // authorising an unrelated local emulator. A registry-less standard
        // Program Files installation has a conservative edition-name fallback.
        private static string BlueStacksConfigForAdb(string adbExePath)
        {
            string adbDir;
            try
            {
                if (string.IsNullOrWhiteSpace(adbExePath)) return null;
                adbDir = NormalizeDirectory(Path.GetDirectoryName(Path.GetFullPath(adbExePath)));
                if (!IsLocalDrivePath(adbDir + Path.DirectorySeparatorChar)) return null;
            }
            catch { return null; }

            var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var editions = new[]
            {
                new[] { @"SOFTWARE\BlueStacks_nxt", "BlueStacks_nxt" },
                new[] { @"SOFTWARE\WOW6432Node\BlueStacks_nxt", "BlueStacks_nxt" },
                new[] { @"SOFTWARE\BlueStacks_msi2", "BlueStacks_msi2" },
                new[] { @"SOFTWARE\WOW6432Node\BlueStacks_msi2", "BlueStacks_msi2" },
                new[] { @"SOFTWARE\BlueStacks", "BlueStacks" },
                new[] { @"SOFTWARE\WOW6432Node\BlueStacks", "BlueStacks" }
            };

            foreach (var edition in editions)
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(edition[0]))
                    {
                        if (key == null) continue;
                        var install = key.GetValue("InstallDir") as string;
                        if (!SameDirectory(adbDir, install)) continue;

                        var configuredRoot = key.GetValue("UserDefinedDir") as string;
                        var configured = SafeConfigPath(configuredRoot);
                        if (configured != null) return configured;

                        if (!string.IsNullOrEmpty(common))
                        {
                            var standard = SafeConfigPath(Path.Combine(common, edition[1]));
                            if (standard != null) return standard;
                        }
                        return null;
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(common)) return null;
            foreach (var edition in editions)
            {
                // Duplicate registry views share the same edition name; the
                // comparison is harmless and keeps this table easy to audit.
                var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                if ((!string.IsNullOrEmpty(programFiles) && SameDirectory(adbDir, Path.Combine(programFiles, edition[1]))) ||
                    (!string.IsNullOrEmpty(programFilesX86) && SameDirectory(adbDir, Path.Combine(programFilesX86, edition[1]))))
                    return SafeConfigPath(Path.Combine(common, edition[1]));
            }
            return null;
        }

        private static string SafeConfigPath(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            try
            {
                var fullRoot = NormalizeDirectory(Path.GetFullPath(root.Trim()));
                if (!IsLocalDrivePath(fullRoot + Path.DirectorySeparatorChar)) return null;
                var path = Path.Combine(fullRoot, "bluestacks.conf");
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        }

        private static string NormalizeDirectory(string path)
        {
            return (path ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool SameDirectory(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            try
            {
                return string.Equals(NormalizeDirectory(Path.GetFullPath(left.Trim())),
                                     NormalizeDirectory(Path.GetFullPath(right.Trim())),
                                     StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // Host commands remain unpinned only when explicitly recognised; all
        // other one-shot commands use -s SERIAL.
        public string Exec(string args, int timeoutMs)
        {
            int requestGeneration = CancellationGeneration;
            lock (_gate)
            {
                if (requestGeneration != CancellationGeneration)
                {
                    SetError("Comando ADB cancelado.");
                    return null;
                }
                bool host = IsHostCommand(args);
                if (!host && !EnsureSerialUnsafe()) return null;
                var run = ExecuteTextRaw(host ? args : TargetArgs(Serial, args), timeoutMs);
                if (!run.Success)
                {
                    SetError(DescribeFailure("Comando ADB falhou", run));
                    return null;
                }
                ClearError();
                return run.Stdout;
            }
        }

        public byte[] ExecBytes(string args, int timeoutMs)
        {
            int requestGeneration = CancellationGeneration;
            lock (_gate)
            {
                if (requestGeneration != CancellationGeneration)
                {
                    SetError("Comando ADB cancelado.");
                    return null;
                }
                if (!EnsureSerialUnsafe()) return null;
                var run = ExecuteBytesRaw(TargetArgs(Serial, args), timeoutMs);
                if (!run.Success)
                {
                    SetError(DescribeFailure("Comando binário ADB falhou", run));
                    return null;
                }
                ClearError();
                return run.Bytes != null && run.Bytes.Length > 0 ? run.Bytes : null;
            }
        }

        private static bool IsHostCommand(string args)
        {
            if (args == null) return false;
            var value = args.TrimStart();
            return value == "devices" || value.StartsWith("devices ", StringComparison.Ordinal) || value == "version";
        }

        private static string TargetArgs(string serial, string args)
        {
            if (!IsSafeSerial(serial)) throw new InvalidOperationException("Serial ADB inválido.");
            return "-s " + serial + " " + (args ?? "");
        }

        private bool EnsureShellUnsafe()
        {
            if (_disposed) { SetError("ADB já foi encerrado."); return false; }
            lock (_shellGate)
            {
                try { if (_shell != null && !_shell.HasExited) return true; }
                catch { }
            }
            CloseShellUnsafe();
            if (!EnsureSerialUnsafe()) return false;
            Process shell = null;
            StreamWriter input = null;
            BlockingCollection<string> lines = null;
            BlockingCollection<string> errorLines = null;
            try
            {
                shell = Process.Start(CreateStartInfo(TargetArgs(Serial, "shell"), true));
                if (shell == null) { SetError("Não consegui iniciar a shell ADB."); return false; }
                input = shell.StandardInput;
                input.AutoFlush = true;
                lines = new BlockingCollection<string>();
                // stderr is diagnostic, not command output.  Keep only a
                // bounded number of lines so a broken adb cannot grow memory.
                errorLines = new BlockingCollection<string>(256);

                var reader = shell.StandardOutput;
                var sink = lines;
                var outputThread = new Thread(delegate()
                {
                    try
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null) sink.Add(line);
                    }
                    catch { }
                    try { sink.CompleteAdding(); } catch { }
                });
                outputThread.IsBackground = true;
                outputThread.Name = "MacroTouch.AdbOutput";
                outputThread.Start();

                var error = shell.StandardError;
                var errorSink = errorLines;
                var errorThread = new Thread(delegate()
                {
                    try
                    {
                        string line;
                        while ((line = error.ReadLine()) != null) errorSink.TryAdd(line);
                    }
                    catch { }
                    try { errorSink.CompleteAdding(); } catch { }
                });
                errorThread.IsBackground = true;
                errorThread.Name = "MacroTouch.AdbError";
                errorThread.Start();

                lock (_shellGate)
                {
                    _shell = shell;
                    _stdin = input;
                    _lines = lines;
                    _errorLines = errorLines;
                }
                return true;
            }
            catch (Exception ex)
            {
                SetError("Não consegui iniciar a shell ADB: " + ex.Message);
                CloseShellObjects(shell, input, lines, errorLines);
                return false;
            }
        }

        public void CloseShell()
        {
            // Run holds _gate while it waits for the remote command.  Taking
            // that same lock here would make Stop wait for the timeout instead
            // of cancelling it.  The generation also covers the small race in
            // which cancellation arrives while a new shell is being started.
            Interlocked.Increment(ref _closeGeneration);
            CloseShellUnsafe();
        }

        public void Dispose()
        {
            _disposed = true;
            Interlocked.Increment(ref _closeGeneration);
            CloseShellUnsafe();
            CloseKeyShell();
        }

        private void CloseShellUnsafe()
        {
            Process shell;
            StreamWriter input;
            BlockingCollection<string> lines;
            BlockingCollection<string> errorLines;
            lock (_shellGate)
            {
                shell = _shell;
                input = _stdin;
                lines = _lines;
                errorLines = _errorLines;
                _shell = null;
                _stdin = null;
                _lines = null;
                _errorLines = null;
            }
            CloseShellObjects(shell, input, lines, errorLines);
        }

        private static void CloseShellObjects(Process shell, StreamWriter input,
                                              BlockingCollection<string> lines,
                                              BlockingCollection<string> errorLines)
        {
            // CompleteAdding wakes a Run currently blocked in TryTake.  Do not
            // dispose these collections here: Dispose racing a live TryTake is
            // explicitly unsupported by BlockingCollection.
            try { if (lines != null) lines.CompleteAdding(); } catch { }
            try { if (errorLines != null) errorLines.CompleteAdding(); } catch { }
            try { if (input != null) input.Close(); } catch { }
            try { if (shell != null && !shell.HasExited) shell.Kill(); } catch { }
            try { if (shell != null) shell.Dispose(); } catch { }
        }

        private bool TryGetShellObjects(out StreamWriter input, out BlockingCollection<string> lines,
                                        out BlockingCollection<string> errorLines)
        {
            lock (_shellGate)
            {
                input = _stdin;
                lines = _lines;
                errorLines = _errorLines;
                return _shell != null && input != null && lines != null && errorLines != null;
            }
        }

        // Runs one Android shell command and checks its actual shell exit code.
        public string Run(string command, int timeoutMs)
        {
            return Run(command, timeoutMs, CancellationGeneration);
        }

        internal string Run(string command, int timeoutMs, int requestGeneration)
        {
            if (_disposed) { SetError("ADB já foi encerrado."); return null; }
            if (string.IsNullOrWhiteSpace(command) || command.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            {
                SetError("Comando shell ADB inválido.");
                return null;
            }
            timeoutMs = ValidTimeout(timeoutMs);
            if (timeoutMs <= 0) { SetError("Tempo limite ADB inválido."); return null; }

            lock (_gate)
            {
                try
                {
                    int closeGeneration = requestGeneration;
                    if (closeGeneration != CancellationGeneration)
                    {
                        SetError("Comando ADB cancelado.");
                        return null;
                    }
                    if (!EnsureShellUnsafe()) return null;
                    if (closeGeneration != CancellationGeneration)
                    {
                        SetError("Comando ADB cancelado.");
                        CloseShellUnsafe();
                        return null;
                    }
                    StreamWriter input;
                    BlockingCollection<string> lines;
                    BlockingCollection<string> errorLines;
                    if (!TryGetShellObjects(out input, out lines, out errorLines))
                    {
                        SetError("A shell ADB foi fechada.");
                        return null;
                    }
                    DrainErrorLines(errorLines, 0);
                    var marker = "__MT_" + Guid.NewGuid().ToString("N") + "__";
                    var prefix = marker + ":";
                    var stopwatch = Stopwatch.StartNew();
                    input.Write(command + "; __mt_ec=$?; echo; echo " + marker + ":$__mt_ec\n");
                    var output = new StringBuilder();
                    while (true)
                    {
                        if (closeGeneration != CancellationGeneration)
                        {
                            SetError("Comando ADB cancelado.");
                            return null;
                        }
                        long remainingLong = timeoutMs - stopwatch.ElapsedMilliseconds;
                        var remaining = (int)Math.Min(int.MaxValue, remainingLong);
                        if (remaining <= 0) { SetError("A shell ADB excedeu o tempo limite."); CloseShellUnsafe(); return null; }
                        string line;
                        if (!lines.TryTake(out line, remaining))
                        {
                            if (closeGeneration != CancellationGeneration)
                            {
                                SetError("Comando ADB cancelado.");
                                return null;
                            }
                            var detail = DrainErrorLines(errorLines, 20);
                            SetError("A shell ADB terminou sem responder" + FormatDetail(detail));
                            CloseShellUnsafe();
                            return null;
                        }
                        if (line.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            int exitCode = -1;
                            if (!int.TryParse(line.Substring(prefix.Length).Trim(), out exitCode) || exitCode != 0)
                            {
                                var detail = DrainErrorLines(errorLines, 20);
                                SetError("Comando Android terminou com erro" +
                                         (exitCode < 0 ? "." : " (código " + exitCode + ")") +
                                         FormatDetail(detail));
                                return null;
                            }
                            LastActionMs = (int)Math.Min(int.MaxValue, stopwatch.ElapsedMilliseconds);
                            ClearError();
                            return output.ToString();
                        }
                        if (output.Length + line.Length + 1 > MaxTextChars)
                        {
                            SetError("A shell ADB produziu saída demais."); CloseShellUnsafe(); return null;
                        }
                        output.AppendLine(line);
                    }
                }
                catch (Exception ex)
                {
                    SetError("Falha na shell ADB: " + ex.Message);
                    CloseShellUnsafe();
                    return null;
                }
            }
        }

        private static string DrainErrorLines(BlockingCollection<string> errors, int waitMs)
        {
            if (errors == null) return "";
            var text = new StringBuilder();
            string line;
            try
            {
                if (waitMs > 0 && errors.TryTake(out line, waitMs)) AppendErrorLine(text, line);
                while (errors.TryTake(out line)) AppendErrorLine(text, line);
            }
            catch (ObjectDisposedException) { }
            return text.ToString();
        }

        private static void AppendErrorLine(StringBuilder text, string line)
        {
            if (string.IsNullOrWhiteSpace(line) || text.Length >= 300) return;
            if (text.Length > 0) text.Append("; ");
            int room = 300 - text.Length;
            text.Append(line.Trim(), 0, Math.Min(room, line.Trim().Length));
        }

        private static string FormatDetail(string detail)
        {
            return string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail + ".";
        }

        public bool Tap(int x, int y)
        {
            return Tap(x, y, CancellationGeneration);
        }

        // How long Android's `input` may take to do one gesture, beyond the
        // gesture itself. It starts a Java program each time: a second when
        // warm, but on an emulator just opened the first ones took over 6 s
        // (seen live on BlueStacks Android 9 and 11), and the 6 s deadline
        // this had made the player count them as failed and skip those steps.
        // Stopping never waits for it (the shell is closed at once).
        internal const int InputDeadlineMs = 20000;

        internal bool Tap(int x, int y, int requestGeneration)
        {
            if (!ValidCoordinate(x) || !ValidCoordinate(y)) { SetError("Coordenada de toque inválida."); return false; }
            return Run("input tap " + x + " " + y, InputDeadlineMs, requestGeneration) != null;
        }

        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs)
        {
            return Swipe(x1, y1, x2, y2, durationMs, CancellationGeneration);
        }

        internal bool Swipe(int x1, int y1, int x2, int y2, int durationMs, int requestGeneration)
        {
            if (!ValidCoordinate(x1) || !ValidCoordinate(y1) || !ValidCoordinate(x2) || !ValidCoordinate(y2) ||
                durationMs < 0 || durationMs > Macro.MaxStepDurationMs)
            {
                SetError("Arrasto ADB fora dos limites seguros.");
                return false;
            }
            return Run("input swipe " + x1 + " " + y1 + " " + x2 + " " + y2 + " " + durationMs,
                       Math.Min(MaxCommandTimeoutMs, durationMs + InputDeadlineMs), requestGeneration) != null;
        }

        private static bool ValidCoordinate(int value)
        {
            return value >= 0 && value <= Macro.MaxCoordinate;
        }

        public bool TryGetScreenSize(out int width, out int height)
        {
            if (TryGetRotatedSize(out width, out height)) return true;
            var output = Run("wm size", 5000);
            return TryParseWmSize(output, out width, out height);
        }

        internal bool TryGetRotatedSize(out int width, out int height)
        {
            var output = Run("dumpsys display | grep -o 'mOverrideDisplayInfo=DisplayInfo{[^}]*'", 5000);
            return TryParseDisplayInfo(output, out width, out height);
        }

        // The size touches are sent in, from Android's DisplayInfo line. Every
        // version writes "real W x H" (the display in its current rotation),
        // before the first "}" the grep stops at. Up to Android 10 an "app W x
        // H" came first and was read; from 11 on it moved after "modes [{",
        // past that "}", so the first "app N x N" left is "largest app", a
        // nearly square size that sent every touch, recording and on-screen
        // point to the wrong place (BlueStacks instances with Android 11/13).
        internal static bool TryParseDisplayInfo(string output, out int width, out int height)
        {
            return TryParseSize(output, @"\breal (\d+) x (\d+)", out width, out height);
        }

        // "wm size" prints the physical size and, when one is set, the override
        // the screen really uses; the override wins.
        internal static bool TryParseWmSize(string output, out int width, out int height)
        {
            return TryParseSize(output, @"Override size: (\d+)x(\d+)", out width, out height) ||
                   TryParseSize(output, @"(\d+)x(\d+)", out width, out height);
        }

        private static bool TryParseSize(string output, string pattern, out int width, out int height)
        {
            width = 0; height = 0;
            if (string.IsNullOrEmpty(output)) return false;
            var match = Regex.Match(output, pattern, RegexOptions.CultureInvariant);
            int w, h;
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out w) ||
                !int.TryParse(match.Groups[2].Value, out h) || w < 16 || h < 16 ||
                w > Macro.MaxCoordinate || h > Macro.MaxCoordinate) return false;
            width = w; height = h;
            return true;
        }

        private TextRun ExecuteTextRaw(string arguments, int timeoutMs)
        {
            var result = new TextRun();
            timeoutMs = ValidTimeout(timeoutMs);
            if (timeoutMs <= 0) { result.Failure = "tempo limite inválido"; return result; }
            try
            {
                using (var process = Process.Start(CreateStartInfo(arguments, false)))
                {
                    if (process == null) { result.Failure = "processo não iniciou"; return result; }
                    var stdout = Task.Factory.StartNew(delegate { return ReadTextLimited(process.StandardOutput, MaxTextChars); },
                        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                    var stderr = Task.Factory.StartNew(delegate { return ReadTextLimited(process.StandardError, MaxErrorChars); },
                        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                    if (!process.WaitForExit(timeoutMs))
                    {
                        result.TimedOut = true;
                        try { process.Kill(); } catch { }
                        try { process.WaitForExit(2000); } catch { }
                    }
                    if (!Task.WaitAll(new Task[] { stdout, stderr }, 3000))
                    {
                        result.Failure = "leitura da saída não terminou";
                        return result;
                    }
                    result.Stdout = stdout.Result.Text;
                    result.Stderr = stderr.Result.Text;
                    result.Truncated = stdout.Result.Truncated || stderr.Result.Truncated;
                    result.ExitCode = !result.TimedOut && process.HasExited ? process.ExitCode : -1;
                    if (result.Truncated) result.Failure = "saída excedeu o limite";
                }
            }
            catch (Exception ex) { result.Failure = ex.Message; }
            return result;
        }

        private BinaryRun ExecuteBytesRaw(string arguments, int timeoutMs)
        {
            var result = new BinaryRun();
            timeoutMs = ValidTimeout(timeoutMs);
            if (timeoutMs <= 0) { result.Failure = "tempo limite inválido"; return result; }
            try
            {
                using (var process = Process.Start(CreateStartInfo(arguments, false)))
                {
                    if (process == null) { result.Failure = "processo não iniciou"; return result; }
                    var stdout = Task.Factory.StartNew(delegate { return ReadBytesLimited(process.StandardOutput.BaseStream, MaxBinaryBytes); },
                        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                    var stderr = Task.Factory.StartNew(delegate { return ReadTextLimited(process.StandardError, MaxErrorChars); },
                        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                    if (!process.WaitForExit(timeoutMs))
                    {
                        result.TimedOut = true;
                        try { process.Kill(); } catch { }
                        try { process.WaitForExit(2000); } catch { }
                    }
                    if (!Task.WaitAll(new Task[] { stdout, stderr }, 3000))
                    {
                        result.Failure = "leitura da saída não terminou";
                        return result;
                    }
                    result.Bytes = stdout.Result.Bytes;
                    result.Stderr = stderr.Result.Text;
                    result.Truncated = stdout.Result.Truncated || stderr.Result.Truncated;
                    result.ExitCode = !result.TimedOut && process.HasExited ? process.ExitCode : -1;
                    if (result.Truncated) result.Failure = "saída excedeu o limite";
                }
            }
            catch (Exception ex) { result.Failure = ex.Message; }
            return result;
        }

        private ProcessStartInfo CreateStartInfo(string arguments, bool interactiveShell)
        {
            var info = new ProcessStartInfo(ExePath, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ErrorDialog = false,
                WorkingDirectory = Path.GetDirectoryName(ExePath),
                RedirectStandardInput = interactiveShell,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                // ADB passes on the device's bytes, which are UTF-8; read in
                // the console's code page, accents came out garbled.
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            try
            {
                info.EnvironmentVariables.Remove("ANDROID_SERIAL");
                info.EnvironmentVariables.Remove("ADB_SERVER_SOCKET");
                info.EnvironmentVariables.Remove("ANDROID_ADB_SERVER_PORT");
            }
            catch { }
            return info;
        }

        private static LimitedText ReadTextLimited(StreamReader reader, int limit)
        {
            var result = new LimitedText();
            var text = new StringBuilder(Math.Min(limit, 8192));
            var buffer = new char[4096];
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                int room = limit - text.Length;
                if (room > 0) text.Append(buffer, 0, Math.Min(room, read));
                if (read > room) result.Truncated = true;
            }
            result.Text = text.ToString();
            return result;
        }

        private static LimitedBytes ReadBytesLimited(Stream stream, int limit)
        {
            var result = new LimitedBytes();
            using (var buffer = new MemoryStream(Math.Min(limit, 1024 * 1024)))
            {
                var chunk = new byte[32768];
                int read;
                while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    int room = limit - (int)buffer.Length;
                    if (room > 0) buffer.Write(chunk, 0, Math.Min(room, read));
                    if (read > room) result.Truncated = true;
                }
                result.Bytes = buffer.ToArray();
            }
            return result;
        }

        private static int ValidTimeout(int timeoutMs)
        {
            return timeoutMs <= 0 ? -1 : Math.Min(timeoutMs, MaxCommandTimeoutMs);
        }

        private static string DescribeFailure(string prefix, RunBase result)
        {
            if (result == null) return prefix + ".";
            if (result.TimedOut) return prefix + ": tempo limite excedido.";
            var detail = !string.IsNullOrWhiteSpace(result.Stderr) ? result.Stderr.Trim() : result.Failure;
            if (string.IsNullOrWhiteSpace(detail) && result.ExitCode != 0) detail = "código " + result.ExitCode;
            if (detail != null && detail.Length > 300) detail = detail.Substring(0, 300) + "…";
            return prefix + (string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail);
        }

        // A new error replaces the problem headline too: a headline left over
        // from an earlier check ("ADB desligado") beside a different sentence
        // told two stories at once.
        private void SetError(string error) { LastError = error; DeviceProblem = null; DeviceProblemPause = null; }
        private void ClearError() { LastError = null; DeviceProblem = null; DeviceProblemPause = null; }

        private class RunBase
        {
            public int ExitCode = -1;
            public bool TimedOut;
            public bool Truncated;
            public string Stderr = "";
            public string Failure;
            public bool Success { get { return !TimedOut && !Truncated && Failure == null && ExitCode == 0; } }
        }

        private sealed class TextRun : RunBase { public string Stdout = ""; }
        private sealed class BinaryRun : RunBase { public byte[] Bytes; }
        private sealed class LimitedText { public string Text = ""; public bool Truncated; }
        private sealed class LimitedBytes { public byte[] Bytes; public bool Truncated; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public IntPtr pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
        }

        private static readonly Guid WintrustActionGenericVerifyV2 =
            new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

        [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid actionId, IntPtr trustData);
    }
}
