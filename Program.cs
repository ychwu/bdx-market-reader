using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("BDX Market Reader")]
[assembly: AssemblyProduct("BDX Market Reader")]

internal static class Program
{
    const string Prefix = "BDX-Market-";
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int pid);

    // The elevated process only sends a wallet to a local pipe. No file paths,
    // commands, URLs, game IDs or trace settings are accepted from the caller.
    static int Send(Guid token, int parent, bool csv)
    {
        using var pipe = new NamedPipeClientStream(".", Prefix + token.ToString("N"),
            PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
        pipe.Connect(5000);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int server) || server != parent) return 2;
        var wallet = new Trace().Capture();
        var data = Encoding.ASCII.GetBytes(wallet.Report(csv));
        pipe.Write(data, 0, data.Length);
        return 0;
    }

    static int Read(string mode)
    {
        string token = Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(Prefix + token, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var connect = pipe.WaitForConnectionAsync();
        using var self = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
            $"--capture {token} {self.Id} {mode}") { UseShellExecute = true, Verb = "runas" };
        using var child = Process.Start(start);
        if (!connect.Wait(10000) || !GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int pid) ||
            pid != child.Id) throw new IOException();
        Console.Error.WriteLine("Open the in-game Central Market within 60 seconds.");
        using var data = new MemoryStream();
        var copy = pipe.CopyToAsync(data);
        if (!child.WaitForExit(80000) || !copy.Wait(5000)) throw new TimeoutException();
        if (child.ExitCode != 0)
        {
            Console.Error.WriteLine(child.ExitCode == 4 ? "No wallet observed before timeout." :
                                    "Market capture failed. Check that exactly one game client is open.");
            return child.ExitCode;
        }
        if (data.Length == 0) throw new InvalidDataException();
        data.WriteTo(Console.OpenStandardOutput());
        return 0;
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 4 && args[0] == "--capture" && Guid.TryParseExact(args[1], "N", out var token)
                && int.TryParse(args[2], out int parent) && (args[3] == "--csv" || args[3] == "--json"))
                return Send(token, parent, args[3] == "--csv");
            if (args.Length == 1 && (args[0] == "--csv" || args[0] == "--json")) return Read(args[0]);
            Console.Error.WriteLine("BDX Market Reader: use --csv or --json to start one capture.");
            return args.Length == 1 && args[0] == "--help" ? 0 : 1;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { return 3; }
        catch (TimeoutException) { return 4; }
        catch (Exception) { Console.Error.WriteLine("Market capture failed."); return 2; }
    }
}
