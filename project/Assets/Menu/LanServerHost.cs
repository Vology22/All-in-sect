using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

namespace AllInSect
{
    internal static class LanServerHost
    {
        internal const string ExecutableName = "AllInSect.Server.exe";
        internal const string CompanionDirectory = "LanServer";
        private static Process server;

        internal static bool IsRunning => server != null && !server.HasExited;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            Stop();
            Application.quitting -= Stop;
            Application.quitting += Stop;
        }

        internal static string FindAddress()
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && IsLanAdapter(adapter))
                .OrderByDescending(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
            {
                foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                    if (!IPAddress.IsLoopback(unicast.Address) && GameSession.TryLanIp(unicast.Address.ToString(), out var address))
                        return address;
            }
            return null;
        }

        private static bool IsLanAdapter(NetworkInterface adapter)
        {
            var type = adapter.NetworkInterfaceType;
            if (type != NetworkInterfaceType.Wireless80211 && type != NetworkInterfaceType.Ethernet
                && type != NetworkInterfaceType.GigabitEthernet && type != NetworkInterfaceType.FastEthernetT)
                return false;
            var description = (adapter.Name + " " + adapter.Description).ToLowerInvariant();
            return !new[] { "openvpn", "wireguard", "tap-windows", "meta tunnel", "hyper-v", "virtualbox", "vmware" }
                .Any(description.Contains);
        }

        internal static int FindHostingPort(string ip)
        {
            var address = IPAddress.Parse(ip);
            for (int port = GameSession.LanPort; port < GameSession.LanPort + 16; port++)
            {
                var loopback = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
                var network = new TcpListener(address, port) { ExclusiveAddressUse = true };
                try
                {
                    loopback.Start();
                    network.Start();
                    return port;
                }
                catch (SocketException error) when (error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
                {
                    // This port is already in use or reserved by Windows.
                }
                catch (SocketException error) when (error.SocketErrorCode == SocketError.AddressNotAvailable)
                {
                    return 0;
                }
                finally
                {
                    network.Stop();
                    loopback.Stop();
                }
            }
            return 0;
        }

        internal static IEnumerator Start(string ip, int port, string instanceId, Action<string> failed)
        {
            Stop();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            var listen = $"{GameSession.LanUrl("127.0.0.1", port)};{GameSession.LanUrl(ip, port)}";
            int parentId;
            using (var player = Process.GetCurrentProcess()) parentId = player.Id;
            var args = $"--lan --LanParentPid={parentId} --LanInstanceId={instanceId} --urls \"{listen}\"";
#if UNITY_EDITOR_WIN
            var project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "server", "AllInSect.Server.csproj"));
            if (!File.Exists(project))
            {
                failed("The LAN server project is missing. Open the full All-in-sect repository.");
                yield break;
            }

            var build = Launch("dotnet", $"build \"{project}\" --nologo", failed);
            if (build == null) yield break;
            using (build)
            {
                var until = Time.realtimeSinceStartup + 40;
                while (!build.HasExited && Time.realtimeSinceStartup < until) yield return null;
                if (!build.HasExited)
                {
                    StopProcess(build);
                    failed("Building the LAN server timed out.");
                    yield break;
                }
                if (build.ExitCode != 0)
                {
                    failed("The LAN server failed to build. Check the Unity Console.");
                    yield break;
                }
            }

            var dll = Path.Combine(Path.GetDirectoryName(project), "bin", "Debug", "net10.0", "AllInSect.Server.dll");
            server = Launch("dotnet", $"\"{dll}\" {args}", failed);
#else
            var exe = Path.Combine(Application.streamingAssetsPath, CompanionDirectory, ExecutableName);
            if (!File.Exists(exe))
            {
                failed("The LAN server is missing. Run the game from the complete Windows build folder.");
                yield break;
            }
            server = Launch(exe, args, failed);
#endif
#else
            failed("Hosting is available in the Windows version.");
            yield break;
#endif
        }

        private static Process Launch(string program, string args, Action<string> failed)
        {
            try
            {
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo(program, args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };
                process.OutputDataReceived += (_, output) => { if (output.Data != null) UnityEngine.Debug.Log(output.Data); };
                process.ErrorDataReceived += (_, output) => { if (output.Data != null) UnityEngine.Debug.LogWarning(output.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                return process;
            }
            catch (Win32Exception error)
            {
                UnityEngine.Debug.LogWarning(error.Message);
                failed("Could not start the LAN server.");
                return null;
            }
        }

        internal static void Stop()
        {
            if (server == null) return;
            StopProcess(server);
            server.Dispose();
            server = null;
        }

        private static void StopProcess(Process process)
        {
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception error) { UnityEngine.Debug.LogWarning(error.Message); }
        }
    }
}
