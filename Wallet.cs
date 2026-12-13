using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class Wallet
{
    // The wire tree compares frequency only. Equal nodes never swap, and the left
    // child wins ties. A standard priority queue need not preserve that behavior.
    sealed class Node
    {
        public int Count;
        public char Symbol;
        public Node Left, Right;
    }

    sealed class Heap
    {
        readonly List<Node> nodes = new List<Node>();
        public int Count => nodes.Count;
        public void Push(Node node)
        {
            int i = Count;
            nodes.Add(node);
            while (i > 0 && nodes[(i - 1) / 2].Count > node.Count)
            {
                nodes[i] = nodes[(i - 1) / 2];
                i = (i - 1) / 2;
            }
            nodes[i] = node;
        }

        public Node Pop()
        {
            Node first = nodes[0], last = nodes[Count - 1];
            nodes.RemoveAt(Count - 1);
            if (Count == 0) return first;
            int i = 0;
            while (2 * i + 1 < Count)
            {
                int child = 2 * i + 1;
                if (child + 1 < Count && nodes[child + 1].Count < nodes[child].Count) child++;
                if (last.Count <= nodes[child].Count) break;
                nodes[i] = nodes[child];
                i = child;
            }
            nodes[i] = last;
            return first;
        }
    }

    internal const int MaxBytes = 2 * 1024 * 1024;
    internal ulong Silver;
    internal readonly List<ulong[]> Rows = new List<ulong[]>();

    static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid market wallet");
    }

    public static Wallet Decode(byte[] frame)
    {
        Require(frame.Length >= 24 && frame.Length <= MaxBytes);
        using var input = new BinaryReader(new MemoryStream(frame));
        Require(input.ReadInt32() == frame.Length && input.ReadInt32() == 0);
        int symbols = input.ReadInt32();
        Require(symbols >= 2 && symbols <= 128 && frame.Length >= 24 + symbols * 8);
        var heap = new Heap();
        var remaining = new int[128];
        long total = 0;
        for (int i = 0; i < symbols; i++)
        {
            int count = input.ReadInt32(), code = input.ReadInt32();
            Require(count > 0 && code >= 0 && code < 128 && remaining[code] == 0);
            remaining[code] = count;
            total += count;
            heap.Push(new Node { Count = count, Symbol = (char)code });
        }
        int bits = input.ReadInt32(), packed = input.ReadInt32(), length = input.ReadInt32();
        int offset = (int)input.BaseStream.Position;
        Require(length == total && length <= bits && bits <= MaxBytes * 8 &&
                packed == frame.Length - offset && packed == (bits + 7) / 8);
        while (heap.Count > 1)
        {
            Node a = heap.Pop(), b = heap.Pop();
            heap.Push(new Node { Count = a.Count + b.Count, Left = a, Right = b });
        }
        Node root = heap.Pop(), node = root;
        var text = new StringBuilder(length);
        for (int i = 0; i < bits; i++)
        {
            node = (frame[offset + i / 8] & (128 >> (i % 8))) == 0 ? node.Left : node.Right;
            if (node.Left != null) continue;
            Require(--remaining[node.Symbol] >= 0);
            text.Append(node.Symbol);
            node = root;
        }
        Require(node == root && text.Length == length);
        return Parse(text.ToString());
    }

    static Wallet Parse(string text)
    {
        int end = text.IndexOf('+');
        Require(end > 0 && end != text.LastIndexOf('+') &&
                text.IndexOf('+', end + 1) == text.LastIndexOf('+'));
        var result = new Wallet();
        bool silver = false;
        foreach (string row in text.Substring(0, end).Split('|'))
        {
            string[] fields = row.Split('_');
            Require(fields.Length == 5);
            var nums = new ulong[5];
            for (int i = 0; i < fields.Length; i++)
            {
                Require(fields[i].Length > 0 && fields[i].Length <= 20);
                foreach (char c in fields[i]) Require(c >= '0' && c <= '9');
                Require(ulong.TryParse(fields[i], out nums[i]));
            }
            ulong kind = nums[0], id = nums[1], sub = nums[2], extra = nums[3], quantity = nums[4];
            if (id == 1)
            {
                Require(!silver && kind == 0 && sub == 0 && extra == 0);
                result.Silver = quantity;
                silver = true;
            }
            else
            {
                Require(id > 1 && id <= uint.MaxValue && sub <= uint.MaxValue &&
                        kind <= uint.MaxValue && quantity > 0 && result.Rows.Count < 65536);
                result.Rows.Add(new[] { id, sub, quantity, kind, extra });
            }
        }
        Require(silver);
        return result;
    }

    public string Report(bool csv)
    {
        var output = new StringBuilder();
        if (csv)
        {
            output.AppendLine("entry,item_id,sub_key,quantity,key_type,field_4");
            output.AppendLine($"silver,1,0,{Silver},0,0");
            foreach (var row in Rows) output.AppendLine("item," + string.Join(",", row));
        }
        else
        {
            output.Append("{\"silver\":").Append(Silver).Append(",\"warehouse\":[");
            foreach (var r in Rows)
            {
                if (output[output.Length - 1] != '[') output.Append(',');
                output.Append($"{{\"item_id\":{r[0]},\"sub_key\":{r[1]},\"quantity\":{r[2]}," +
                              $"\"key_type\":{r[3]},\"field_4\":{r[4]}}}");
            }
            output.Append("]}");
        }
        return output.ToString();
    }
}
