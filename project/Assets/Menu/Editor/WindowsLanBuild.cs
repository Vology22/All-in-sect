using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AllInSect.Editor
{
    internal sealed class WindowsLanBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneWindows64) return;

            var unityProject = Directory.GetParent(Application.dataPath).FullName;
            var serverProject = Path.GetFullPath(Path.Combine(unityProject, "..", "server", "AllInSect.Server.csproj"));
            if (!File.Exists(serverProject))
                throw new BuildFailedException("The LAN server project is missing. Build from the full All-in-sect repository.");

            var stagedBundle = Path.Combine(unityProject, "Library", "LanServerBundle");
            var arguments = $"publish \"{serverProject}\" --configuration Release --runtime win-x64 --self-contained true "
                + $"-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None --output \"{stagedBundle}\"";
            using var publish = new Process
            {
                StartInfo = new ProcessStartInfo("dotnet", arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            try { publish.Start(); }
            catch (System.ComponentModel.Win32Exception error)
            {
                throw new BuildFailedException("The .NET SDK is required to package the Windows LAN server. " + error.Message);
            }

            var output = publish.StandardOutput.ReadToEndAsync();
            var errors = publish.StandardError.ReadToEndAsync();
            if (!publish.WaitForExit(180_000))
            {
                publish.Kill();
                throw new BuildFailedException("Publishing the Windows LAN server timed out.");
            }
            Task.WaitAll(output, errors);
            if (publish.ExitCode != 0)
                throw new BuildFailedException("Could not publish the Windows LAN server.\n" + output.Result + errors.Result);

            var player = Path.GetFullPath(report.summary.outputPath);
            var data = Path.Combine(Path.GetDirectoryName(player), Path.GetFileNameWithoutExtension(player) + "_Data");
            var destination = Path.Combine(data, "StreamingAssets", "LanServer");
            Directory.CreateDirectory(destination);
            const string serverExecutable = "AllInSect.Server.exe";
            File.Copy(Path.Combine(stagedBundle, serverExecutable), Path.Combine(destination, serverExecutable), true);
            UnityEngine.Debug.Log("Packaged All-in-sect LAN server.");
        }
    }
}
