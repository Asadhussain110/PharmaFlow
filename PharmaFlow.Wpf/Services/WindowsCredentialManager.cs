using System;
using System.Runtime.InteropServices;
using System.Text;

namespace PharmaFlow.Wpf.Services
{
    internal static class WindowsCredentialManager
    {
        private const int CRED_TYPE_GENERIC = 1;
        private const int CRED_PERSIST_SESSION = 1;
        private const int CRED_PERSIST_LOCAL_MACHINE = 2;
        private const int CRED_PERSIST_ENTERPRISE = 3;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public IntPtr TargetName;
            public IntPtr Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public IntPtr TargetAlias;
            public IntPtr UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredWrite([In] ref CREDENTIAL userCredential, [In] uint flags);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredRead(string target, uint type, uint flags, out IntPtr pCredential);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern void CredFree([In] IntPtr buffer);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredDelete(string target, uint type, uint flags);

        public static bool WriteCredential(string target, string secret, int persist = CRED_PERSIST_ENTERPRISE)
        {
            var blob = Encoding.Unicode.GetBytes(secret);
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                Persist = (uint)persist,
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = Marshal.AllocCoTaskMem(blob.Length),
                TargetName = Marshal.StringToCoTaskMemUni(target)
            };
            try
            {
                Marshal.Copy(blob, 0, cred.CredentialBlob, blob.Length);
                var write = CredWrite(ref cred, 0);
                return write;
            }
            finally
            {
                if (cred.CredentialBlob != IntPtr.Zero) Marshal.FreeCoTaskMem(cred.CredentialBlob);
                if (cred.TargetName != IntPtr.Zero) Marshal.FreeCoTaskMem(cred.TargetName);
            }
        }

        public static string? ReadCredential(string target)
        {
            if (!CredRead(target, CRED_TYPE_GENERIC, 0, out var pCred)) return null;
            try
            {
                var cred = Marshal.PtrToStructure<CREDENTIAL>(pCred);
                if (cred.CredentialBlobSize == 0 || cred.CredentialBlob == IntPtr.Zero) return null;
                var blob = new byte[cred.CredentialBlobSize];
                Marshal.Copy(cred.CredentialBlob, blob, 0, blob.Length);
                return Encoding.Unicode.GetString(blob);
            }
            finally
            {
                CredFree(pCred);
            }
        }

        public static bool DeleteCredential(string target)
        {
            return CredDelete(target, CRED_TYPE_GENERIC, 0);
        }
    }
}
