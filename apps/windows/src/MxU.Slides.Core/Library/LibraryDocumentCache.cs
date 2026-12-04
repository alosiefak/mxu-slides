using System.Security.Cryptography;
using System.Text;

namespace MxU.Slides.Core.Library;

/// <summary>
/// One file holding a copy of every document file in a library, so the app can open a library of
/// thousands of songs by reading one file instead of thousands.
/// <para>
/// <b>Why it's needed.</b> The library keeps one small JSON file per song. Opening a file costs far
/// more than reading it: Windows finds it on the disk and the antivirus looks inside before the
/// app gets the first byte. With 4,356 songs on a PC that had just been switched on, that came to
/// 33 seconds before the app had a window. One big file is opened once.
/// </para>
/// <para>
/// <b>How it stays right.</b> The cache is only ever a copy. Beside each copy it keeps the file's
/// size and the time Windows says it was last written. When the library opens, the app still
/// lists every folder (which is quick: a listing doesn't open the files), and uses a copy only
/// when its file's size and time are exactly what they were. A file that's new or changed is read
/// from the disk; a file that's gone is left out. The whole cache ends with a checksum, so a
/// damaged or half-written one is ignored. Deleting it is always safe: the next start reads the
/// files and makes it again.
/// </para>
/// <para>
/// Windows-only, and kept in the PC's local data folder, not in the library: the Mac never sees
/// it, and it doesn't travel with a backup or a synced folder.
/// </para>
/// </summary>
public sealed class LibraryDocumentCache
{
    /// <summary>One document file's copy: where it lives, what the folder listing said about it, and its bytes.</summary>
    public readonly record struct Entry(string Folder, string FileName, long Length, long WriteTicks, ReadOnlyMemory<byte> Bytes);

    private const string Magic = "MxU Slides document cache 1";
    private const int HashLength = 32; // SHA-256

    private readonly Dictionary<string, Entry> entries;

    private LibraryDocumentCache(Dictionary<string, Entry> entries) => this.entries = entries;

    public int Count => entries.Count;

    /// <summary>
    /// The copy of a file, when the cache has one made from exactly this size and time.
    /// </summary>
    public bool TryGet(string folder, string fileName, long length, long writeTicks, out ReadOnlyMemory<byte> bytes)
    {
        if (entries.TryGetValue(Key(folder, fileName), out var entry) && entry.Length == length && entry.WriteTicks == writeTicks)
        {
            bytes = entry.Bytes;
            return true;
        }
        bytes = default;
        return false;
    }

    public bool Has(string folder, string fileName) => entries.ContainsKey(Key(folder, fileName));

    // Windows file names don't tell capitals apart, so neither does the cache.
    private static string Key(string folder, string fileName) => (folder + "/" + fileName).ToUpperInvariant();

    /// <summary>
    /// Reads a cache file made for the library at <paramref name="libraryRoot"/>. Null when there's
    /// none, when it was made for another library, or when it's damaged in any way: the caller then
    /// reads the document files themselves, which is always right.
    /// </summary>
    public static LibraryDocumentCache? Read(string file, string libraryRoot)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var all = File.ReadAllBytes(file);
            if (all.Length < HashLength) return null;
            var body = all.Length - HashLength;
            if (!SHA256.HashData(all.AsSpan(0, body)).AsSpan().SequenceEqual(all.AsSpan(body))) return null;

            using var reader = new BinaryReader(new MemoryStream(all, 0, body, writable: false), Encoding.UTF8);
            if (reader.ReadString() != Magic) return null;
            if (!string.Equals(reader.ReadString(), RootKey(libraryRoot), StringComparison.Ordinal)) return null;
            var count = reader.ReadInt32();
            var found = new Dictionary<string, Entry>(count, StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var folder = reader.ReadString();
                var name = reader.ReadString();
                var length = reader.ReadInt64();
                var ticks = reader.ReadInt64();
                var size = reader.ReadInt32();
                var at = (int)reader.BaseStream.Position;
                if (size < 0 || at + size > body) return null;
                // The copies stay where they are in the one big array: nothing is copied again.
                found[Key(folder, name)] = new Entry(folder, name, length, ticks, all.AsMemory(at, size));
                reader.BaseStream.Position = at + size;
            }
            return new LibraryDocumentCache(found);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException or FormatException or ArgumentException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the cache: to a temporary file first, then swapped in, so a power cut never leaves
    /// half a cache under the real name (and the checksum would catch it if it did).
    /// </summary>
    public static void Write(string file, string libraryRoot, IReadOnlyCollection<Entry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var hashing = new HashingStream(stream, hash))
            using (var writer = new BinaryWriter(hashing, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(Magic);
                writer.Write(RootKey(libraryRoot));
                writer.Write(entries.Count);
                foreach (var entry in entries)
                {
                    writer.Write(entry.Folder);
                    writer.Write(entry.FileName);
                    writer.Write(entry.Length);
                    writer.Write(entry.WriteTicks);
                    writer.Write(entry.Bytes.Length);
                    writer.Write(entry.Bytes.Span);
                }
            }
            stream.Write(hash.GetHashAndReset());
        }
        File.Move(temp, file, overwrite: true);
    }

    private static string RootKey(string libraryRoot) => Path.GetFullPath(libraryRoot).TrimEnd('\\', '/').ToUpperInvariant();

    /// <summary>Passes everything written through to a file, adding it to a checksum on the way.</summary>
    private sealed class HashingStream(Stream inner, IncrementalHash hash) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            hash.AppendData(buffer);
            inner.Write(buffer);
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
