using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace AllInSect
{
    internal static class AccountTokenStore
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private const int CredentialTypeGeneric = 1;
        private const int CredentialPersistLocalMachine = 2;
        private const int ErrorNotFound = 1168;
        private static readonly string TargetName = "AllInSect:OnlineSession:" + GameSession.OnlineAddress;
#endif
        private static string memoryToken;

        internal static string Read()
        {
            if (!string.IsNullOrEmpty(memoryToken)) return memoryToken;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            try { return memoryToken = ReadWindows() ?? ""; }
            catch (Win32Exception error)
            {
                Debug.LogWarning("Could not read the saved game session: " + error.Message);
                return "";
            }
#else
            return memoryToken ?? "";
#endif
        }

        internal static void Save(string token)
        {
            if (token is null || token.Length != 64 || !token.All(Uri.IsHexDigit))
                throw new ArgumentException("Invalid game session token.", nameof(token));
            memoryToken = token;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            try { SaveWindows(token); }
            catch (Win32Exception error)
            {
                Debug.LogWarning("The game session will last only until the game closes: " + error.Message);
            }
#endif
        }

        internal static void Delete()
        {
            memoryToken = null;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            try { DeleteWindows(); }
            catch (Win32Exception error) { Debug.LogWarning("Could not remove the saved game session: " + error.Message); }
#endif
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private static string ReadWindows()
        {
            if (!CredReadW(TargetName, CredentialTypeGeneric, 0, out IntPtr pointer))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorNotFound) return null;
                throw new Win32Exception(error);
            }

            byte[] bytes = null;
            try
            {
                var credential = Marshal.PtrToStructure<Credential>(pointer);
                if (credential.CredentialBlobSize <= 0 || credential.CredentialBlobSize > 256) return null;
                bytes = new byte[credential.CredentialBlobSize];
                Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                string token = Encoding.UTF8.GetString(bytes);
                return token.Length == 64 && token.All(Uri.IsHexDigit) ? token : null;
            }
            finally
            {
                if (bytes != null) CryptographicOperations.ZeroMemory(bytes);
                CredFree(pointer);
            }
        }

        private static void SaveWindows(string token)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(token);
            IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var credential = new Credential
                {
                    Type = CredentialTypeGeneric,
                    TargetName = TargetName,
                    CredentialBlobSize = bytes.Length,
                    CredentialBlob = blob,
                    Persist = CredentialPersistLocalMachine,
                    UserName = Environment.UserName
                };
                if (!CredWriteW(ref credential, 0))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
                Marshal.FreeHGlobal(blob);
            }
        }

        private static void DeleteWindows()
        {
            if (!CredDeleteW(TargetName, CredentialTypeGeneric, 0))
            {
                int error = Marshal.GetLastWin32Error();
                if (error != ErrorNotFound) throw new Win32Exception(error);
            }
        }

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredReadW(string targetName, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredWriteW(ref Credential credential, int flags);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredDeleteW(string targetName, int type, int flags);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr buffer);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Credential
        {
            public int Flags;
            public int Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }
#endif
    }
}
