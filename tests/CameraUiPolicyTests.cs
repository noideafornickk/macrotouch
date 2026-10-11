using System;

namespace MacroTouch.Tests
{
    // Offline policy boundaries: no window is opened and no input is sent.
    // Compile with src/*.cs except Program.cs and /main:MacroTouch.Tests.CameraUiPolicyTests.
    public static class CameraUiPolicyTests
    {
        private static int _checks;

        private static void Check(bool condition, string message)
        {
            _checks++;
            if (!condition) throw new Exception(message);
        }

        public static int Main()
        {
            try
            {
                RunChecks();
                Console.WriteLine("PASS: camera UI policy " + _checks + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        public static void RunChecks()
        {
                // The first press may come from the app's button. The worker
                // waits for the exact game to regain focus before any gesture.
                Check(!MainForm.CameraFocusRequiredForStage(false, false),
                      "first Rodar cannot be pressed in the app");
                // Only confirmation and the one-shot permit require that the
                // person pressed Rodar in the target game itself.
                Check(MainForm.CameraFocusRequiredForStage(true, false),
                      "second Rodar no longer requires game focus");
                Check(MainForm.CameraFocusRequiredForStage(false, true),
                      "one-shot permit no longer requires game focus");

                // The profile decodes PPM with integer truncation. Both edges
                // of the audited safe patch must decode to the taught pixel.
                for (int x = CameraProfile.SafeFloorClient.Left;
                     x < CameraProfile.SafeFloorClient.Right; x++)
                {
                    int ppm = MainForm.CameraPpmForPixel(x, 1366);
                    Check((long)ppm * 1366 / CameraProfile.PpmScale == x,
                          "horizontal taught point moved to another pixel");
                }
                for (int y = CameraProfile.SafeFloorClient.Top;
                     y < CameraProfile.SafeFloorClient.Bottom; y++)
                {
                    int ppm = MainForm.CameraPpmForPixel(y, 705);
                    Check((long)ppm * 705 / CameraProfile.PpmScale == y,
                          "vertical taught point moved to another pixel");
                }

                // SaveSlot may return false solely because settings.json
                // failed after the macro file was already saved.
                Check(!MainForm.CameraFileSavedDespiteSettingsFailure(true),
                      "unsaved macro treated as persisted");
                Check(MainForm.CameraFileSavedDespiteSettingsFailure(false),
                      "saved macro profile would be reverted in memory");
        }
    }
}
