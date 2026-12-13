# BDX Market Reader

Built for the [BDX app](https://bdx.gg/app).

**BDX Market Reader is READ-ONLY.** You open Central Market yourself. The reader can’t move items, spend silver, or place orders.

- It doesn’t read or modify game memory, hook into the game client, or change game files.
- It doesn’t send or modify network packets.
- It doesn’t automate gameplay in any way. It runs no macros and sends no keyboard, mouse, or controller inputs.

The reader shows the items and silver in your Black Desert Online Central Market warehouse. It excludes items listed for sale and silver reserved for buy orders.

You can also [download the reader](https://github.com/ychwu/bdx-market-reader/releases/latest) and [save a CSV without BDX](#save-your-warehouse-to-a-csv).

## Why does Windows ask for administrator permission?

When you open Central Market, the game asks for your warehouse contents. The reader uses a Windows diagnostic feature called Event Tracing for Windows (ETW) to read the same reply your game receives. You don’t need to sign in again or give the reader your password.

Windows restricts access to tracing because it can expose sensitive information. When you approve the prompt, a separate copy of the reader starts the trace. **Only that copy runs as administrator.** You can leave BDX and PowerShell running normally.

The reader filters events to the game client and checks request addresses to find the warehouse response. It processes the data in its own memory and stops after reading a complete response or after 60 seconds. It doesn’t save a trace file.

Only the silver balance and item details go back to BDX or your terminal. If you export a CSV, anyone with the file can see those holdings.

## How can I check my download?

Each [release](https://github.com/ychwu/bdx-market-reader/releases) lists a SHA-256 checksum, a fingerprint of the exact file we published. You can check it **without running the reader**.

1. Open the folder containing `BDXMarketReader.exe` in File Explorer.
2. Click the address bar, type `powershell`, and press Enter.
3. Paste these two lines and press Enter.

   ```powershell
   (Get-FileHash .\BDXMarketReader.exe -Algorithm SHA256).Hash
   (Get-AuthenticodeSignature .\BDXMarketReader.exe).Status
   ```

- **Checksum** — All 64 characters should match the SHA-256 on the release page for your version. Capitalization doesn’t matter.
- **Signature** — Look for `Valid`. This means Windows verified the file’s digital signature.

**If either check fails, don’t run the file.** Download it again from the release page. A match confirms you have the published file. To see what it does, you can [review the source](#review-the-source).

## Save your warehouse to a CSV

You’ll need 64-bit Windows and .NET Framework 4.8. Double-clicking the EXE won’t start a capture.

1. In game, close Central Market if it’s open. You can stay logged in. Make sure only one game client is running.
2. In the [PowerShell window you opened above](#how-can-i-check-my-download), run this command.

   ```powershell
   .\BDXMarketReader.exe --csv | Set-Content -Encoding UTF8 "warehouse-$(Get-Date -Format yyyyMMdd-HHmmss).csv"
   ```

3. Approve the Windows prompt. Wait for PowerShell to say **Open the in-game Central Market within 60 seconds**.
4. Switch back to the game and open Central Market. Once the PowerShell prompt returns, look for a file like `warehouse-20261213-143000.csv` next to the reader.

The first data row shows your silver balance in the `quantity` column. Each item row lists an item ID and quantity. Keep the `sub_key` column if you’re comparing items that share an ID. If the reader times out, close Central Market and repeat from step 2.

## Review the source

[Program.cs](Program.cs) handles elevation and passes the result between processes. [Trace.cs](Trace.cs) limits the trace to the game and selects the warehouse response. [Wallet.cs](Wallet.cs) decodes and validates it, then formats the output as CSV or JSON (`--json`).

To compare a signed download with the source, check out the matching release tag and run [build.ps1](build.ps1). Then run [verify.ps1](verify.ps1) with the downloaded EXE and your **locally generated** checksum.

```powershell
.\verify.ps1 "$HOME\Downloads\BDXMarketReader.exe" .\build\SHA256SUMS
```

Signing changes the file’s hash. The script verifies the BDX signing profile, then checks that the underlying executable matches your build.
