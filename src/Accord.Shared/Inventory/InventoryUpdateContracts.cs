namespace Accord.Shared.Inventory;

public sealed record InventoryUpdateStatus(string State);
public sealed record InventoryUpdateDetails(string State, bool Enabled, IReadOnlyList<string> PendingMigrations);
public sealed record InventoryUpdateRequest(bool BackupConfirmed);
