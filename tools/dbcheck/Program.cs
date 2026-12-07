using System;
using Microsoft.Data.Sqlite;
using System.IO;

var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var dbPath = Path.Combine(appData, "PharmaFlow", "pharmaflow.db");

if (!File.Exists(dbPath))
{
    Console.Error.WriteLine($"Database not found: {dbPath}");
    Environment.Exit(2);
}

using var conn = new SqliteConnection($"Data Source={dbPath}");
conn.Open();

string[] tablesToCheck = new[] { "Suppliers", "PurchaseOrders", "PurchaseOrderItems" };
using var cmd = conn.CreateCommand();
cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name IN ('Suppliers','PurchaseOrders','PurchaseOrderItems');";
using var reader = cmd.ExecuteReader();
var found = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
while (reader.Read()) found.Add(reader.GetString(0));

foreach (var t in tablesToCheck)
{
    Console.WriteLine($"{t}: {(found.Contains(t) ? "FOUND" : "MISSING")}");
}

if (tablesToCheck.All(t => found.Contains(t)))
{
    Console.WriteLine("Smoke test passed.");
    Environment.Exit(0);
}
else
{
    Console.Error.WriteLine("Smoke test failed: one or more tables missing.");
    Environment.Exit(3);
}
