using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PharmaFlow.SetKey;

// PharmaFlow.SetKey
// Usage:
//   dotnet run --project PharmaFlow.SetKey -- --key GroqApiKey --userid <user-guid>
// If --userid is omitted, the key is stored as a global secret.

string? keyName = "GroqApiKey";
string? userId = null;
string? providedValue = null;
bool migrateToWindows = false;
bool verify = false;
bool testApi = false;
bool readFromStdin = false;

for (int i = 0; i < args.Length; i++)
{
    var a = args[i];
    if (a == "--key" && i + 1 < args.Length) { keyName = args[++i]; }
    else if (a == "--userid" && i + 1 < args.Length) { userId = args[++i]; }
    else if (a == "--value" && i + 1 < args.Length) { providedValue = args[++i]; }
    else if (a == "--help" || a == "-h") { ShowHelp(); return; }
    else if (a == "--migrate-to-windows") { migrateToWindows = true; }
    else if (a == "--verify") { verify = true; }
    else if (a == "--test-api") { testApi = true; }
    else if (a == "--stdin") { readFromStdin = true; }
}

string value;
if (!string.IsNullOrEmpty(providedValue))
{
    value = providedValue;
}
else
{
    // If caller requested stdin or input is redirected, read all stdin
    if (readFromStdin || Console.IsInputRedirected)
    {
        using var sr = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        value = sr.ReadToEnd().Trim();
        if (string.IsNullOrEmpty(value))
        {
            Console.WriteLine("No data received on stdin.");
            return;
        }
    }
    else
    {
        Console.Write($"Enter value for {keyName}: ");
        value = ReadPasswordMasked();
        Console.WriteLine();
    }
}

try
{
    if (migrateToWindows)
    {
        MigrateSecretsToWindowsCredentialManager();
        return;
    }

    if (verify)
    {
        VerifySecret(keyName);
        return;
    }

    if (testApi)
    {
        TestApiKey(keyName).GetAwaiter().GetResult();
        return;
    }

    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    var dir = Path.Combine(appData, "PharmaFlow", "secrets");
    Directory.CreateDirectory(dir);

    var fileName = string.IsNullOrEmpty(userId)
        ? $"global_{keyName}.secret"
        : $"{userId}_{keyName}.secret";

    var path = Path.Combine(dir, fileName);

    var bytes = Encoding.UTF8.GetBytes(value);
    var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
    var base64 = Convert.ToBase64String(protectedBytes);

    File.WriteAllText(path, base64);
    Console.WriteLine($"Stored {keyName} {(string.IsNullOrEmpty(userId) ? "globally" : "for user " + userId)} at {path}");
}
catch (Exception ex)
{
    Console.WriteLine("Error: " + ex.Message);
}

static void MigrateSecretsToWindowsCredentialManager()
{
    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    var dir = Path.Combine(appData, "PharmaFlow", "secrets");
    if (!Directory.Exists(dir))
    {
        Console.WriteLine("No secrets folder found.");
        return;
    }

    var files = Directory.GetFiles(dir, "*.secret");
    foreach (var f in files)
    {
        try
        {
            var base64 = File.ReadAllText(f);
            var protectedBytes = Convert.FromBase64String(base64);
            var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            var value = Encoding.UTF8.GetString(bytes);

            // derive target name from filename: global_key or {userid}_{key}
            var name = Path.GetFileNameWithoutExtension(f);
            string target;
            if (name.StartsWith("global_"))
            {
                target = $"PharmaFlow:global:{name.Substring(7)}";
            }
            else
            {
                // split first '_' to get userid and key
                var idx = name.IndexOf('_');
                if (idx > 0 && Guid.TryParse(name.Substring(0, idx), out var guid))
                {
                    var key = name.Substring(idx + 1);
                    target = $"PharmaFlow:user:{guid}:{key}";
                }
                else
                {
                    target = $"PharmaFlow:legacy:{name}";
                }
            }

            var ok = CredentialInterop.WriteCredential(target, value);
            if (!ok)
            {
                Console.WriteLine($"Failed to write {target} (write returned false)");
                continue;
            }

            // verify by reading back
            var readBack = CredentialInterop.ReadCredential(target);
            if (readBack == null)
            {
                Console.WriteLine($"Wrote {target} but readback failed. Keeping original file: {f}");
                continue;
            }

            if (readBack == value)
            {
                try
                {
                    File.Delete(f);
                    Console.WriteLine($"Migrated and deleted {f} -> {target}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Migrated {f} -> {target} but failed to delete file: {ex.Message}");
                }
            }
            else
            {
                Console.WriteLine($"Readback mismatch for {target}; keeping file {f}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed {f}: {ex.Message}");
        }
    }
}

static void VerifySecret(string key)
{
    var target = $"PharmaFlow:global:{key}";
    try
    {
        var cm = CredentialInterop.ReadCredential(target);
        if (cm != null)
        {
            Console.WriteLine($"Credential Manager: found target {target}");
            Console.WriteLine(Mask(cm));
            return;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "PharmaFlow", "secrets");
        var fileName = $"global_{key}.secret";
        var path = Path.Combine(dir, fileName);
        if (File.Exists(path))
        {
            var base64 = File.ReadAllText(path);
            var protectedBytes = Convert.FromBase64String(base64);
            var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            var value = Encoding.UTF8.GetString(bytes);
            Console.WriteLine($"DPAPI file: found {path}");
            Console.WriteLine(Mask(value));
            return;
        }

        Console.WriteLine("Secret not found in Credential Manager or DPAPI file store.");
    }
    catch (Exception ex)
    {
        Console.WriteLine("Verify error: " + ex.Message);
    }
}

static string Mask(string s)
{
    if (string.IsNullOrEmpty(s)) return "(empty)";
    if (s.Length <= 4) return new string('*', s.Length);
    return s.Substring(0, 2) + new string('*', Math.Max(0, s.Length - 4)) + s.Substring(s.Length - 2);
}

static async System.Threading.Tasks.Task TestApiKey(string key)
{
    try
    {
        // read from Credential Manager first
        var target = $"PharmaFlow:global:{key}";
        var secret = CredentialInterop.ReadCredential(target);
        if (secret == null)
        {
            // fallback to DPAPI file
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "PharmaFlow", "secrets");
            var path = Path.Combine(dir, $"global_{key}.secret");
            if (File.Exists(path))
            {
                var base64 = File.ReadAllText(path);
                var protectedBytes = Convert.FromBase64String(base64);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                secret = Encoding.UTF8.GetString(bytes);
            }
        }

        if (string.IsNullOrEmpty(secret))
        {
            Console.WriteLine("No API key found to test.");
            return;
        }

        using var http = new System.Net.Http.HttpClient();
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secret);
        http.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

        // Call the Groq OpenAI-compatible chat completions endpoint
        var url = "https://api.groq.com/openai/v1/chat/completions";
        Console.WriteLine($"Testing API key by POSTing to {url} ...");

        var payload = new
        {
            model = "llama-3.3-70b-versatile",
            messages = new[] { new { role = "user", content = "Hello" } }
        };

        var json = System.Text.Json.JsonSerializer.Serialize(payload);
        using var content = new System.Net.Http.StringContent(json, Encoding.UTF8, "application/json");
        var resp = await http.PostAsync(url, content);
        Console.WriteLine($"HTTP {((int)resp.StatusCode)} {resp.StatusCode}");
        var body = await resp.Content.ReadAsStringAsync();
        if (!string.IsNullOrEmpty(body))
        {
            var snippet = body.Length > 2000 ? body.Substring(0, 2000) : body;
            Console.WriteLine("Response body snippet:");
            Console.WriteLine(snippet);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("API test error: " + ex.Message);
    }
}

// P/Invoke helper moved to CredentialInterop.cs to keep this file top-level-statement friendly.

static string ReadPasswordMasked()
{
    var sb = new StringBuilder();
    ConsoleKeyInfo key;
    while ((key = Console.ReadKey(true)).Key != ConsoleKey.Enter)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            if (sb.Length > 0)
            {
                sb.Length--;
                Console.Write("\b \b");
            }
        }
        else if (!char.IsControl(key.KeyChar))
        {
            sb.Append(key.KeyChar);
            Console.Write('*');
        }
    }
    return sb.ToString();
}

static void ShowHelp()
{
    Console.WriteLine("PharmaFlow.SetKey - store a DPAPI-protected secret for PharmaFlow");
    Console.WriteLine("Options:");
    Console.WriteLine("  --key <name>       Setting key name (default: GroqApiKey)");
    Console.WriteLine("  --userid <guid>    Store for specific user (per-user). Omit for global.");
    Console.WriteLine("  --value <value>    Provide the secret value as an argument (avoid in shells).");
    Console.WriteLine("  --stdin             Read secret value from stdin (useful for installers)");
}
