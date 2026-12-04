using System;
using System.IO;
using System.Text;

public class FileParser
{
    public byte[] Buffer;
    public int Pointer;
    public long Length;

    public FileParser(string path)
    {
        Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);

        if (file == null)
        {
            Buffer = [];
            Length = 0;
        }
        else
        {
            Length = (long)file.GetLength();
            Buffer = file.GetBuffer(Length);
            file.Close();
        }

        Pointer = 0;
    }

    public FileParser(byte[] buffer)
    {
        Buffer = buffer ?? [];
        Length = Buffer.Length;
        Pointer = 0;
    }

    /// <summary>
    /// Bytes left between <see cref="Pointer"/> and the end of the buffer
    /// </summary>
    public long Remaining => Math.Max(0, Length - Pointer);

    private void checkBounds(long amount)
    {
        // long math so a huge length from a corrupt header can't overflow past the check
        if (amount < 0 || Pointer < 0 || (long)Pointer + amount > Length)
        {
            throw new EndOfStreamException($"Attempted to read {amount} bytes at offset {Pointer} beyond stream length of {Length}.");
        }
    }

    public byte[] Get(int length)
    {
        checkBounds(length);
        Pointer += length;
        return Buffer[(Pointer - length)..Pointer];
    }

    public void Skip(int length)
    {
        checkBounds(length);
        Pointer += length;
    }

    public void Seek(long pointer)
    {
        if (pointer < 0 || pointer > Length)
        {
            throw new EndOfStreamException($"Attempted to seek to offset {pointer} outside stream length of {Length}.");
        }

        Pointer = (int)pointer;
    }

    public string GetString(int length)
    {
        checkBounds(length);
        Pointer += length;
        return Encoding.UTF8.GetString(Buffer, Pointer - length, length);
    }

    public string GetLine()
    {
        if (Pointer < 0 || Pointer >= Length)
        {
            return string.Empty;
        }

        int start = Pointer;
        int newline = Array.IndexOf(Buffer, (byte)'\n', start, (int)(Length - start));
        int end = newline < 0 ? (int)Length : newline;

        // Consume the newline itself; a \r before it stays in the line, as it did before
        Pointer = newline < 0 ? end : end + 1;

        return Encoding.UTF8.GetString(Buffer, start, end - start);
    }

    public bool GetBool()
    {
        checkBounds(1);
        Pointer += 1;
        return BitConverter.ToBoolean(Buffer, Pointer - 1);
    }

    public float GetFloat()
    {
        checkBounds(4);
        Pointer += 4;
        return BitConverter.ToSingle(Buffer, Pointer - 4);
    }

    public double GetDouble()
    {
        checkBounds(8);
        Pointer += 8;
        return BitConverter.ToDouble(Buffer, Pointer - 8);
    }

    public ushort GetUInt8()
    {
        return Get(1)[0];
    }

    public ushort GetUInt16()
    {
        checkBounds(2);
        Pointer += 2;
        return BitConverter.ToUInt16(Buffer, Pointer - 2);
    }

    public uint GetUInt32()
    {
        checkBounds(4);
        Pointer += 4;
        return BitConverter.ToUInt32(Buffer, Pointer - 4);
    }

    public ulong GetUInt64()
    {
        checkBounds(8);
        Pointer += 8;
        return BitConverter.ToUInt64(Buffer, Pointer - 8);
    }
}
