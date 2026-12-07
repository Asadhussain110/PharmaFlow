; Inno Setup example: seed Groq API key after install using PharmaFlow.SetKey.exe (reads from stdin)
; Place this snippet in your main .iss script or include it as an external file.
; Security notes:
; - Prefer writing the API key to a temporary file with restrictive ACLs from your installer, then pipe it into the seeder.
; - Avoid passing the API key on the command line.
; - Remove the temp file as soon as seeding completes.

#define AppExeName "PharmaFlow.SetKey.exe"

[Files]
; Install the seeder CLI into the application folder alongside the app (optional if you package it separately)
; Source: "..\PharmaFlow.SetKey\bin\Release\PharmaFlow.SetKey.exe"; DestDir: "{app}"; Flags: ignoreversion

[Code]
; Optional: helper to write a temp key file with restrictive permissions before calling the seeder.
; The installer author is responsible for how the secret is supplied to the installer (e.g., prompt, secure vault, CI variable).

[Run]
; Example 1: Pipe a temporary key file into the seeder using cmd.exe. This runs the seeder as the installing user (use runascurrentuser).
; Ensure the installer has created {tmp}\pharmaflow_api.key with restricted ACLs beforehand.
Filename: "{cmd}"; Parameters: "/C type ""{tmp}\pharmaflow_api.key"" | ""{app}\%AppExeName%"" --key GroqApiKey --stdin"; Flags: runhidden runascurrentuser waituntilterminated; StatusMsg: "Seeding PharmaFlow API key..."

; Example 2: Use PowerShell to read from an environment variable and pipe to seeder (safer than passing on the command line).
; This example reads from environment variable PHARMAFLOW_GROQ_KEY (installer should set it first) and pipes into seeder.
;Filename: "{win}\system32\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -NonInteractive -Command \"if ($env:PHARMAFLOW_GROQ_KEY) { $env:PHARMAFLOW_GROQ_KEY | & '""{app}\%AppExeName%""' --key GroqApiKey --stdin } else { exit 0 }\""; Flags: runhidden runascurrentuser waituntilterminated; StatusMsg: "Seeding PharmaFlow API key from environment..."

; Cleanup step: remove the temp key file after seeding (if you used a temp file).
Filename: "{cmd}"; Parameters: "/C if exist ""{tmp}\pharmaflow_api.key"" del /Q ""{tmp}\pharmaflow_api.key"""; Flags: runhidden runascurrentuser; StatusMsg: "Cleaning up temporary API key file..."

; Notes for integrators:
; - On Windows, ensure the Install mode runs the post-install run entries under the intended user context. Use the "runascurrentuser" flag so the seeder writes per-user credentials for the logged-in user.
; - If you need to seed global credentials (machine-wide), run the seeder under an administrative account and call with the appropriate switch (or adjust the seeder to support machine scope).
; - For unattended installers, have your CI pipeline securely write the API key to a temporary file on the build machine or pass via secure property and set the environment variable for the installer process.
; - Test the installer on a clean VM to validate the seeder runs and the application reads credentials from Windows Credential Manager / DPAPI fallback as implemented.
