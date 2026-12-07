namespace PharmaFlow.Wpf.Messages
{
    /// <summary>
    /// Fired by WebSocketServerService when the mobile scanner sends a barcode.
    /// SaleViewModel and InwardViewModel subscribe — but only process if IsActive.
    /// </summary>
    public record ScanReceivedMessage(string RawGs1, string SourceIp);

    /// <summary>
    /// Fired by WebSocketServerService when the phone connects or disconnects.
    /// MainViewModel subscribes to update the toolbar connection indicator.
    /// </summary>
    public record ConnectionChangedMessage(bool IsConnected, string? ClientIp);

    /// <summary>
    /// Fired by SalesService ONLY when a sale causes stock to cross below ReorderLevel
    /// for the first time (stockBefore >= level && stockAfter &lt; level).
    /// MainViewModel shows a toast — NOT fired on every sale.
    /// </summary>
    public record LowStockAlertMessage(
        Guid ProductId,
        string ProductName,
        int StockAfter,
        int ReorderLevel);

    /// <summary>
    /// Fired by SalesService after successful transaction commit.
    /// Payload is a lightweight DTO — NOT the EF tracked Sale entity.
    /// DashboardViewModel uses this to refresh KPIs without polling.
    /// </summary>
    public record SaleCompletedMessage(
        Guid SaleId,
        decimal TotalAmount,
        DateTime SaleDate,
        string PaymentMethodName);
}
