namespace PharmaFlow.Wpf.Services.Printing
{
    /// <summary>
    /// Selects the appropriate receipt renderer.
    /// Priority: ThermalReceiptRenderer if the configured printer is in InstalledPrinters.
    /// Fallback: PrintDialogReceiptRenderer (always available).
    /// IsAvailable is checked via static OS list — no connection opened (Feedback fix #4).
    /// </summary>
    public sealed class ReceiptRendererFactory : IReceiptRendererFactory
    {
        private readonly ReceiptPrinter _rawPrinter;

        public ReceiptRendererFactory(ReceiptPrinter rawPrinter)
        {
            _rawPrinter = rawPrinter;
        }

        public IReceiptRenderer GetRenderer(string? printerName)
        {
            var thermal = new ThermalReceiptRenderer(_rawPrinter, printerName);
            if (thermal.IsAvailable)
                return thermal;

            return new PrintDialogReceiptRenderer();
        }
    }
}
