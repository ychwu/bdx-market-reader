using System;
using System.IO;
using System.Text;

internal static class Tests
{
    // Synthetic wallet encoded with the reference heap, with tied frequencies,
    // a 64-bit balance and distinct subkeys for the same item.
    const string Sample = "kgAAAAAAAAANAAAACgAAADAAAAAMAAAAXwAAAAMAAAAxAAAABAAAADIAAAABAAAAMwAAAAIAAAA0AAAAAQAAADUAAAAEAAAANgAAAAIAAAA3AAAAAQAAADgAAAABAAAAOQAAAAIAAAB8AAAAAgAAACsAAACQAAAAEgAAAC0AAABsmbD8Pu9/8cBi7G7aDF2Zh5w=";

    static byte[] Request(string path)
    {
        byte[] url = Encoding.Unicode.GetBytes("https://example.invalid/" + path + "\0");
        byte[] request = new byte[45 + url.Length];
        Encoding.ASCII.GetBytes("POST\0").CopyTo(request, 32);
        url.CopyTo(request, 37);
        return request;
    }

    static byte[] Chunk(byte[] frame, int start, int count)
    {
        byte[] chunk = new byte[24 + count];
        BitConverter.GetBytes(count).CopyTo(chunk, 20);
        Array.Copy(frame, start, chunk, 24, count);
        return chunk;
    }

    static void Main()
    {
        byte[] frame = Convert.FromBase64String(Sample);
        var reader = new Trace();
        reader.Accept(17, Request("other"));
        reader.Accept(129, Chunk(frame, 0, frame.Length));
        var request = Request("TradeMarket/GetMyWalletList");
        reader.Accept(17, request);
        var corrupt = (byte[])frame.Clone();
        corrupt[12]++;
        reader.Accept(129, Chunk(corrupt, 0, corrupt.Length));
        reader.Accept(17, request);
        reader.Accept(129, Chunk(frame, 0, 3));
        if (reader.Result != null) throw new InvalidDataException();
        reader.Accept(129, Chunk(frame, 3, frame.Length - 3));
        var result = reader.Result;
        if (result.Silver != 12345678901 || result.Rows.Count != 2 ||
            !result.Report(true).Contains("item,206,2,6,0,7") ||
            !result.Report(false).Contains("\"sub_key\":0,\"quantity\":4"))
            throw new InvalidDataException();
        Console.WriteLine("Synthetic response and decoder checks passed.");
    }
}
