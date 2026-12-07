using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services.Printing
{
    /// <summary>
    /// Abstraction over receipt output: thermal ESC/POS or print-dialog fallback.
    /// </summary>
    public interface IReceiptRenderer
    {
        /// <summary>
        /// True if the underlying output device is available right now.
        /// Must NOT open a connection — checked via static metadata only.
        /// </summary>
        bool IsAvailable { get; }

        Task<bool> PrintAsync(ReceiptData data);
    }

    /// <summary>
    /// Creates the appropriate renderer for the configured printer.
    /// Selection order: ThermalReceiptRenderer if printer is installed → PrintDialogReceiptRenderer fallback.
    /// </summary>
    public interface IReceiptRendererFactory
    {
        IReceiptRenderer GetRenderer(string? printerName);
    }
}
