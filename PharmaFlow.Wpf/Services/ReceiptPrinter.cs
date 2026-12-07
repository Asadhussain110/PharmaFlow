using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing.Printing;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// ESC/POS thermal printer service for 80mm printers.
    /// Uses Win32 winspool.drv for RAW printing. Falls back to PrintDialog.
    /// </summary>
    public class ReceiptPrinter
    {
        // ── Win32 P/Invoke for RAW printing ──────────────────────────────────

        [DllImport("winspool.drv", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, IntPtr pd);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern int StartDocPrinter(IntPtr hPrinter, int level, ref DOCINFO di);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBuf, int dwCount, out int dwWritten);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DOCINFO
        {
            [MarshalAs(UnmanagedType.LPStr)] public string pDocName;
            [MarshalAs(UnmanagedType.LPStr)] public string? pOutputFile;
            [MarshalAs(UnmanagedType.LPStr)] public string pDataType;
        }

        // ── ESC/POS command constants ─────────────────────────────────────────
        private static readonly byte[] ESC_INIT       = { 0x1B, 0x40 };           // Initialize
        private static readonly byte[] ESC_CENTER      = { 0x1B, 0x61, 0x01 };    // Center align
        private static readonly byte[] ESC_LEFT        = { 0x1B, 0x61, 0x00 };    // Left align
        private static readonly byte[] ESC_BOLD_ON     = { 0x1B, 0x45, 0x01 };    // Bold on
        private static readonly byte[] ESC_BOLD_OFF    = { 0x1B, 0x45, 0x00 };    // Bold off
        private static readonly byte[] ESC_DOUBLE_SIZE = { 0x1D, 0x21, 0x11 };    // Double height+width
        private static readonly byte[] ESC_NORMAL_SIZE = { 0x1D, 0x21, 0x00 };    // Normal size
        private static readonly byte[] ESC_CUT         = { 0x1D, 0x56, 0x42, 0x00 }; // Partial cut
        private static readonly byte[] LF              = { 0x0A };

        private const int RECEIPT_WIDTH = 42; // 80mm thermal = ~42 chars @ 12 cpi

        // ── Public API ───────────────────────────────────────────────────────

        public List<string> GetInstalledPrinters()
        {
            var printers = new List<string>();
            foreach (string p in PrinterSettings.InstalledPrinters)
                printers.Add(p);
            return printers;
        }

        /// <summary>
        /// Sends pre-built ESC/POS bytes directly to the printer.
        /// Used by ThermalReceiptRenderer so it can build its own layout
        /// without depending on the old ReceiptData record.
        /// </summary>
        public bool PrintRaw(string printerName, byte[] escPosBytes)
            => SendRawToPrinter(printerName, escPosBytes, "PharmaFlow Receipt");

        private static byte[] Enc(string s) =>
            Encoding.GetEncoding("IBM437").GetBytes(s); // Code Page 437 — standard for ESC/POS

        // ── Raw Win32 Printer Send ────────────────────────────────────────────

        private static bool SendRawToPrinter(string printerName, byte[] bytes, string docName)
        {
            if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
                return false;

            try
            {
                var di = new DOCINFO { pDocName = docName, pDataType = "RAW" };
                if (StartDocPrinter(hPrinter, 1, ref di) == 0) return false;

                if (!StartPagePrinter(hPrinter)) { EndDocPrinter(hPrinter); return false; }

                IntPtr ptr = Marshal.AllocCoTaskMem(bytes.Length);
                try
                {
                    Marshal.Copy(bytes, 0, ptr, bytes.Length);
                    WritePrinter(hPrinter, ptr, bytes.Length, out _);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(ptr);
                }

                EndPagePrinter(hPrinter);
                EndDocPrinter(hPrinter);
                return true;
            }
            finally
            {
                ClosePrinter(hPrinter);
            }
        }
    }
}
