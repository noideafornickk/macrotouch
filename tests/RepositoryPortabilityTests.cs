using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace MacroTouch.Tests
{
    // Test-only configuration. No production source reads these variables.
    // Fixtures are read in place; never copied into the repository or modified.
    internal static class CameraFixtureOptions
    {
        internal const string Flag = "MT_TESTE_CAMERA_FIXTURES";
        internal const string Root = "MT_TESTE_CAMERA_FIXTURES_ROOT";

        internal static bool Enabled { get { return Environment.GetEnvironmentVariable(Flag) == "1"; } }

        internal static string NormalizeRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
                throw new InvalidOperationException("Camera fixtures require an explicit absolute external root.");
            string full = Path.GetFullPath(path);
            // Windows treats C:relative and \relative as rooted, but neither
            // identifies an absolute external fixture root independently of cwd.
            if (!string.Equals(Path.GetPathRoot(path).Replace('/', '\\'), Path.GetPathRoot(full).Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Camera fixture root cannot depend on the current directory or drive.");
            if (!Directory.Exists(full))
                throw new DirectoryNotFoundException("Camera fixture root does not exist: " + full);
            return full;
        }

        internal static string RequireRoot()
        {
            if (!Enabled)
                throw new InvalidOperationException("Camera fixture tests require explicit opt-in; they cannot count as passed without pictures/helper.");
            string full = NormalizeRoot(Environment.GetEnvironmentVariable(Root));
            if (!Directory.Exists(Path.Combine(full, "tests", "evidence", "camera-probe")) ||
                !File.Exists(Path.Combine(full, "tests", "manual", "camera-vision-helper", "lib", "CameraVisionHelper.exe")))
                throw new FileNotFoundException("Camera pictures/helper are missing in the explicit external fixture root.");
            return full;
        }
    }

    internal static class ReleaseFixtureOptions
    {
        internal const string Root = "MT_TESTE_RELEASE_ROOT";

        internal static string RequireExe(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
                throw new InvalidOperationException("Test release requires an explicit absolute root.");
            string full = Path.GetFullPath(root);
            if (!string.Equals(Path.GetPathRoot(root).Replace('/', '\\'), Path.GetPathRoot(full).Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test release root cannot depend on the current directory or drive.");
            string bin = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if (!full.StartsWith(bin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test release must be built inside this test run's .bin folder.");
            if (!Directory.Exists(full))
                throw new DirectoryNotFoundException("Test release root does not exist: " + full);
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Test release root cannot be a link.");
            string exe = Path.Combine(full, "MacroTouch.exe");
            string config = exe + ".config";
            if (!File.Exists(exe) || !File.Exists(config))
                throw new FileNotFoundException("Test release executable/configuration is missing: " + full);
            if ((File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(config) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Test release executable/configuration cannot be links.");
            var metadata = FileVersionInfo.GetVersionInfo(exe);
            Version version;
            if (metadata.ProductName != "MacroTouch" || metadata.CompanyName != "Adriner" ||
                !Version.TryParse(metadata.FileVersion, out version) || version.Major <= 0 ||
                metadata.ProductVersion != metadata.FileVersion)
                throw new InvalidOperationException("Test release must carry real MacroTouch product/company/version metadata.");
            var assembly = AssemblyName.GetAssemblyName(exe);
            if (assembly.Name != "MacroTouch" || assembly.Version != version)
                throw new InvalidOperationException("Test release assembly and file metadata disagree.");
            return exe;
        }
    }

    internal static class RepositoryPortabilityTests
    {
        internal static void RunChecks()
        {
            string previousFlag = Environment.GetEnvironmentVariable(CameraFixtureOptions.Flag);
            string previousRoot = Environment.GetEnvironmentVariable(CameraFixtureOptions.Root);
            string folder = Path.Combine(Path.GetTempPath(), "mt-repository-options-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Flag, null);
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Root, null);
                Check(!CameraFixtureOptions.Enabled, "Camera fixtures enabled without opt-in.");
                Refuses(CameraFixtureOptions.RequireRoot, "Missing opt-in was accepted.");
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Root, folder);
                Refuses(CameraFixtureOptions.RequireRoot, "Root without opt-in was accepted.");
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Flag, "true");
                Check(!CameraFixtureOptions.Enabled, "A non-explicit opt-in was accepted.");
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Flag, "1");
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Root, null);
                Check(CameraFixtureOptions.Enabled, "Explicit opt-in was not recognized.");
                Refuses(CameraFixtureOptions.RequireRoot, "Opt-in without root was accepted.");
                Refuses(delegate { return CameraFixtureOptions.NormalizeRoot(" "); }, "Whitespace root was accepted.");
                Refuses(delegate { return CameraFixtureOptions.NormalizeRoot("relative-fixtures"); }, "Relative root was accepted.");
                Refuses(delegate { return CameraFixtureOptions.NormalizeRoot(Path.GetPathRoot(folder).Substring(0, 2) + "relative-fixtures"); }, "Drive-relative root was accepted.");
                Refuses(delegate { return CameraFixtureOptions.NormalizeRoot(@"\relative-fixtures"); }, "Current-drive-relative root was accepted.");
                Refuses(delegate { return CameraFixtureOptions.NormalizeRoot(Path.Combine(folder, "absent")); }, "Missing root was accepted.");
                Check(CameraFixtureOptions.NormalizeRoot(folder) == Path.GetFullPath(folder), "Explicit root was not normalized.");
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Root, folder);
                Refuses(CameraFixtureOptions.RequireRoot, "Empty folder was accepted as fixture package.");
                Check(Directory.GetFileSystemEntries(folder).Length == 0, "Resolving fixtures wrote data into their folder.");
                ReleaseBoundaries(folder);
            }
            finally
            {
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Flag, previousFlag);
                Environment.SetEnvironmentVariable(CameraFixtureOptions.Root, previousRoot);
                Directory.Delete(folder);
            }
        }

        private static void ReleaseBoundaries(string externalFolder)
        {
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe(null); }, "Missing release root was accepted.");
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe("relative-release"); }, "Relative release root was accepted.");
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe(Path.GetPathRoot(externalFolder).Substring(0, 2) + "relative-release"); }, "Drive-relative release root was accepted.");
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe(@"\relative-release"); }, "Current-drive-relative release root was accepted.");
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe(externalFolder); }, "External/installed release root was accepted.");
            string empty = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "empty-release-" + Guid.NewGuid().ToString("N"));
            Refuses(delegate { return ReleaseFixtureOptions.RequireExe(empty); }, "Absent release folder was accepted.");
            Directory.CreateDirectory(empty);
            try
            {
                Refuses(delegate { return ReleaseFixtureOptions.RequireExe(empty); }, "Empty release folder was accepted.");
                Check(Directory.GetFileSystemEntries(empty).Length == 0, "Resolving a release created fake files/metadata.");
                string releaseRoot = Environment.GetEnvironmentVariable(ReleaseFixtureOptions.Root);
                if (releaseRoot != null)
                {
                    string actual = ReleaseFixtureOptions.RequireExe(releaseRoot);
                    Check(File.Exists(actual), "Fresh real release was not recognized.");
                    // Isolate each missing-file frontier. These are exact copies
                    // of this run's real build, never manufactured PE metadata.
                    string copiedExe = Path.Combine(empty, "MacroTouch.exe");
                    string copiedConfig = copiedExe + ".config";
                    File.Copy(actual, copiedExe);
                    Refuses(delegate { return ReleaseFixtureOptions.RequireExe(empty); }, "Real release exe without its configuration was accepted.");
                    File.Delete(copiedExe);
                    File.Copy(actual + ".config", copiedConfig);
                    Refuses(delegate { return ReleaseFixtureOptions.RequireExe(empty); }, "Real configuration without its executable was accepted.");
                    File.Delete(copiedConfig);
                }
            }
            finally
            {
                foreach (string name in new[] { "MacroTouch.exe", "MacroTouch.exe.config" })
                {
                    string path = Path.Combine(empty, name);
                    if (File.Exists(path)) File.Delete(path);
                }
                Directory.Delete(empty);
            }
        }

        private static void Refuses(Func<string> action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            catch (DirectoryNotFoundException) { return; }
            catch (FileNotFoundException) { return; }
            throw new Exception(message);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
