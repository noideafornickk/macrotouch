using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MacroTouch
{
    // Keys into Android (3.4), written straight into its virtual keyboard
    // (/dev/input/eventN, "AT Translated Set 2 keyboard" on BlueStacks), the
    // way a real keyboard would. The shell of adb is in the input group, so no
    // root is needed, and it works with BlueStacks behind other windows or
    // minimized: measured on Roblox, 27/09/2026.
    //
    // A shell of its own, never the taps' one: `input tap` takes about a
    // second on Android 9, and a key's release must not wait behind it. The
    // keyboard is opened once (exec 3>) and each event is written by a shell
    // builtin (print -u3, octal escapes: mksh has no \x), so there is no
    // process per key: about 1 ms from here to Android.
    public partial class Adb
    {
        private readonly object _keyGate = new object();
        private readonly object _keyStateGate = new object();
        private Process _keyShell;
        private StreamWriter _keyInput;
        private BlockingCollection<string> _keyLines;
        private string _keySerial;
        private int _keyEventBytes;
        private readonly List<int> _keysDown = new List<int>();
        private readonly HashSet<int> _keysConfirmed = new HashSet<int>();
        private string _heldKeySerial;
        private int _keyMarks;
        private int _keyCancelGeneration, _keyOperationGeneration;
        private long _keyOperationDeadline;
        internal Func<bool> KeyEnsureForTests = null;
        internal Func<int, bool, bool> KeyWriteForTests = null;

        // Why the last key could not be sent, in words; null when it was.
        public string KeyProblem { get; private set; }

        internal const int KeyReplyMs = 3000;

        public bool SendKey(Step key, bool down)
        {
            return SendKey(key, down, null);
        }

        public bool SendKey(Step key, bool down, Func<bool> cancelled)
        {
            if (key == null || !key.IsKey) return false;
            int code = KeyNames.LinuxCode(key.KeyVk, key.KeyScan);
            if (code <= 0) { KeyProblem = "a tecla " + key.KeyName + " não existe no Android"; return false; }
            int generation = Volatile.Read(ref _keyCancelGeneration);
            if (!EnterKeyOperation(generation, down ? 12000 : KeyReplyMs, cancelled)) return false;
            try
            {
                lock (_keyStateGate)
                {
                    if (!down && !_keysDown.Contains(code)) return true;
                    if (down && _keysDown.Contains(code))
                    {
                        if (_keysConfirmed.Contains(code)) return true;
                        KeyProblem = "a tecla tem uma soltura pendente; confira o teclado antes de rodar novamente";
                        return false;
                    }
                    if (_keysDown.Count > 0 && _heldKeySerial != Serial)
                    { KeyProblem = "as teclas pendentes pertencem a outra instância do Android"; return false; }
                }
                if (KeyOperationCancelled || (cancelled != null && cancelled()) || !EnsureKeyShellLocked()) return false;
                // The command can reach Android even when its ACK is lost.
                // Own a possible down BEFORE writing it, and keep it until an
                // up has been acknowledged. Never adopt another serial.
                bool sent = WriteKeyLocked(code, down);
                if (!sent) return false;
                lock (_keyStateGate)
                {
                    if (down) _keysConfirmed.Add(code);
                    else { _keysDown.Remove(code); _keysConfirmed.Remove(code); }
                }
                KeyProblem = null;
                return true;
            }
            finally { Monitor.Exit(_keyGate); }
        }

        public void ReleaseKeys()
        {
            ReleasePendingKeys();
        }

        public bool HasPendingKeys { get { lock (_keyStateGate) return _keysDown.Count > 0; } }

        // One bounded cleanup pass, only over keys possibly sent by us. A
        // failed up never drops the remaining keys or changes their owner.
        public bool ReleasePendingKeys()
        {
            if (!HasPendingKeys) return true;
            int generation = Volatile.Read(ref _keyCancelGeneration);
            if (!EnterKeyOperation(generation, KeyReplyMs, null)) return false;
            try
            {
                List<int> codes;
                lock (_keyStateGate)
                {
                    if (_heldKeySerial != Serial)
                    { KeyProblem = "as teclas pendentes pertencem a outra instância do Android"; return false; }
                    codes = new List<int>(_keysDown);
                }
                if (!EnsureKeyShellLocked()) return false;
                for (int i = codes.Count - 1; i >= 0; i--)
                {
                    if (KeyOperationCancelled) break;
                    if (WriteKeyLocked(codes[i], false)) lock (_keyStateGate)
                    { _keysDown.Remove(codes[i]); _keysConfirmed.Remove(codes[i]); }
                }
                return !HasPendingKeys;
            }
            finally { Monitor.Exit(_keyGate); }
        }

        // No lock, shell I/O, sleep or cleanup here: Stop also runs on the UI
        // thread and must reach the other player immediately.
        public void CancelKeyWait() { Interlocked.Increment(ref _keyCancelGeneration); }

        private bool EnterKeyOperation(int generation, int budgetMs, Func<bool> cancelled)
        {
            long end = Stopwatch.GetTimestamp() + (long)(budgetMs * (double)Stopwatch.Frequency / 1000);
            while (true)
            {
                if (_disposed || generation != Volatile.Read(ref _keyCancelGeneration) ||
                    (cancelled != null && cancelled()) || Stopwatch.GetTimestamp() >= end)
                { KeyProblem = "operação de teclado cancelada ou sem resposta"; return false; }
                if (!Monitor.TryEnter(_keyGate, 25)) continue;
                _keyOperationGeneration = generation;
                _keyOperationDeadline = end;
                if (!KeyOperationCancelled) return true;
                Monitor.Exit(_keyGate);
            }
        }

        private bool KeyOperationCancelled
        {
            get
            {
                return _disposed || _keyOperationGeneration != Volatile.Read(ref _keyCancelGeneration) ||
                    Stopwatch.GetTimestamp() >= _keyOperationDeadline;
            }
        }

        public void CloseKeyShell()
        {
            CancelKeyWait();
            // A worker waiting for a reply observes cancellation within 25 ms.
            // Closing/disposal never waits for its lock on the UI thread.
            if (Monitor.TryEnter(_keyGate))
            {
                try { CloseKeyShellLocked(); } finally { Monitor.Exit(_keyGate); }
            }
            else ThreadPool.QueueUserWorkItem(delegate { lock (_keyGate) CloseKeyShellLocked(); });
        }

        private bool EnsureKeyShellLocked()
        {
            if (KeyOperationCancelled) { KeyProblem = "operação de teclado cancelada"; return false; }
            var stand = KeyEnsureForTests;
            if (stand != null) return stand();
            if (_disposed) { KeyProblem = "o ADB já foi encerrado"; return false; }
            string serial = Serial;
            try
            {
                if (_keyShell != null && !_keyShell.HasExited && _keySerial == serial && !string.IsNullOrEmpty(serial)) return true;
            }
            catch { }
            CloseKeyShellLocked();
            if (string.IsNullOrEmpty(serial))
            {
                // Discovery owns another, potentially slow transport lock.
                // Playback's target/health check must choose the device first.
                KeyProblem = "o BlueStacks ainda não está conectado; confira o emulador antes de rodar";
                return false;
            }
            try
            {
                var shell = Process.Start(CreateStartInfo(TargetArgs(serial, "shell"), true));
                if (shell == null) { KeyProblem = "não consegui abrir a shell do ADB"; return false; }
                var lines = new BlockingCollection<string>(512);
                var reader = shell.StandardOutput;
                var t = new Thread(delegate()
                {
                    try { string line; while ((line = reader.ReadLine()) != null) lines.TryAdd(line); }
                    catch { }
                    try { lines.CompleteAdding(); } catch { }
                });
                t.IsBackground = true;
                t.Name = "MacroTouch.AdbKeys";
                t.Start();
                var err = shell.StandardError;
                var te = new Thread(delegate() { try { while (err.ReadLine() != null) { } } catch { } });
                te.IsBackground = true;
                te.Start();
                _keyShell = shell;
                _keyInput = shell.StandardInput;
                _keyInput.AutoFlush = true;
                _keyLines = lines;
                _keySerial = serial;

                int exit;
                string listing = KeyRunLocked("getevent -pl 2>/dev/null", 8000, out exit);
                string device = KeyboardDevice(listing);
                if (device == null) { KeyProblem = "o Android deste BlueStacks não mostrou um teclado"; CloseKeyShellLocked(); return false; }
                string abi = KeyRunLocked("getprop ro.product.cpu.abi", KeyReplyMs, out exit) ?? "";
                _keyEventBytes = abi.Contains("64") ? 24 : 16;
                string writable = KeyRunLocked("[ -w " + device + " ] && echo sim || echo nao", KeyReplyMs, out exit) ?? "";
                if (!writable.Contains("sim")) { KeyProblem = "o BlueStacks não deixa escrever no teclado do Android"; CloseKeyShellLocked(); return false; }
                if (KeyRunLocked("exec 3>" + device, KeyReplyMs, out exit) == null || exit != 0)
                {
                    KeyProblem = "não consegui abrir o teclado do Android";
                    CloseKeyShellLocked();
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                KeyProblem = "não consegui abrir a shell do ADB: " + ex.Message;
                CloseKeyShellLocked();
                return false;
            }
        }

        // The key and the report that ends it, in one write.
        private bool WriteKeyLocked(int code, bool down)
        {
            if (KeyOperationCancelled) { KeyProblem = "operação de teclado cancelada"; return false; }
            var stand = KeyWriteForTests;
            if (stand == null && (_keyInput == null || _keyLines == null)) return false;
            if (down) lock (_keyStateGate)
            {
                if (_keysDown.Count == 0) _heldKeySerial = Serial;
                if (!_keysDown.Contains(code)) _keysDown.Add(code);
            }
            if (stand != null) return stand(code, down);
            int exit;
            string command = "print -n -u3 -- \"" + EventOctal(_keyEventBytes, 1, code, down ? 1 : 0) +
                             EventOctal(_keyEventBytes, 0, 0, 0) + "\"";
            if (KeyRunLocked(command, KeyReplyMs, out exit) == null) return false;
            if (exit != 0) { KeyProblem = "o Android recusou a tecla"; return false; }
            return true;
        }

        // Runs one line in the key shell and waits for its marker. Null: no
        // answer in time (the shell is closed then).
        private string KeyRunLocked(string command, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            var input = _keyInput;
            var lines = _keyLines;
            if (input == null || lines == null) return null;
            string marker = "__MTK" + (++_keyMarks) + "__";
            try
            {
                // A stuck pipe must be cancellable just like a missing ACK.
                var write = input.WriteAsync(command + "; echo " + marker + ":$?\n");
                while (!write.Wait(25))
                    if (KeyOperationCancelled) { CloseKeyShellLocked(); KeyProblem = "operação de teclado cancelada"; return null; }
            }
            catch { KeyProblem = "a shell do ADB fechou"; return null; }
            var output = new StringBuilder();
            var clock = Stopwatch.StartNew();
            while (true)
            {
                if (KeyOperationCancelled)
                { KeyProblem = "operação de teclado cancelada ou sem resposta"; CloseKeyShellLocked(); return null; }
                int left = (int)Math.Max(0, timeoutMs - clock.ElapsedMilliseconds);
                string line;
                if (left <= 0 || lines.IsCompleted)
                {
                    KeyProblem = "o Android não respondeu à tecla";
                    CloseKeyShellLocked();
                    return null;
                }
                if (!lines.TryTake(out line, Math.Min(25, left))) continue;
                if (line.StartsWith(marker + ":", StringComparison.Ordinal))
                {
                    int.TryParse(line.Substring(marker.Length + 1).Trim(), out exitCode);
                    return output.ToString();
                }
                if (output.Length < 256 * 1024) output.AppendLine(line);
            }
        }

        private void CloseKeyShellLocked()
        {
            var shell = _keyShell;
            var input = _keyInput;
            var lines = _keyLines;
            _keyShell = null;
            _keyInput = null;
            _keyLines = null;
            _keySerial = null;
            try { if (lines != null) lines.CompleteAdding(); } catch { }
            try { if (shell != null && !shell.HasExited) shell.Kill(); } catch { }
            // Closing a StreamWriter may flush, or refuse while WriteAsync is
            // pending. Close the pipe itself first so neither path can wait
            // indefinitely on a reader that stopped consuming input.
            try { if (input != null) input.BaseStream.Dispose(); } catch { }
            try { if (input != null) input.Close(); } catch { }
            try { if (shell != null) shell.Dispose(); } catch { }
        }

        // One input_event as mksh octal escapes: time (zeros; the kernel stamps
        // it), type, code, value. 24 bytes on a 64-bit Android, 16 on 32-bit.
        internal static string EventOctal(int size, int type, int code, int value)
        {
            var b = new byte[size];
            int at = size - 8;
            b[at] = (byte)type; b[at + 1] = (byte)(type >> 8);
            b[at + 2] = (byte)code; b[at + 3] = (byte)(code >> 8);
            b[at + 4] = (byte)value; b[at + 5] = (byte)(value >> 8); b[at + 6] = (byte)(value >> 16); b[at + 7] = (byte)(value >> 24);
            var s = new StringBuilder(size * 5);
            foreach (var x in b) s.Append("\\0").Append(Convert.ToString(x, 8).PadLeft(3, '0'));
            return s.ToString();
        }

        // From `getevent -pl`: the first device named like a keyboard that has
        // the W key; failing that, any device with it. Null: none.
        internal static string KeyboardDevice(string listing)
        {
            if (string.IsNullOrEmpty(listing)) return null;
            string path = null, name = "", keyboard = null, any = null;
            bool hasW = false;
            Action close = delegate
            {
                if (path == null || !hasW) return;
                if (keyboard == null && name.IndexOf("keyboard", StringComparison.OrdinalIgnoreCase) >= 0) keyboard = path;
                if (any == null) any = path;
            };
            foreach (var raw in listing.Split('\n'))
            {
                var line = raw.Trim();
                var add = Regex.Match(line, @"^add device \d+:\s*(/dev/input/event\d+)$");
                if (add.Success)
                {
                    close();
                    path = add.Groups[1].Value;
                    name = "";
                    hasW = false;
                    continue;
                }
                if (line.StartsWith("name:", StringComparison.Ordinal)) { name = line.Substring(5).Trim(); continue; }
                if (Regex.IsMatch(line, @"\bKEY_W\b")) hasW = true;
            }
            close();
            return keyboard ?? any;
        }
    }
}
