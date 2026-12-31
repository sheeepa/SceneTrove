using System.Buffers.Binary;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Formats;

internal static class FormatResults
{
    static void Require(bool valid)
    {
        if (!valid) throw new ReadFailure("invalid_format_response");
    }

    internal static string Code(string? value)
    {
        if (value is not { Length: >= 1 and <= 80 } ||
            !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new ReadFailure("invalid_format_response");
        return value;
    }

    internal static FormatObservation Missing(string format, string status, FormatDependency[] references) =>
        new(Code(status), format, "unverified", "", "", "", [null, null, null], null,
            null, null, null, null, null, null, null, null, "", [], references, null, status, null);

    internal static FormatObservation Report(WorkerFacts facts, string format, bool preview, byte[] png,
        FormatDependency[] references)
    {
        Require(facts.Format == format && facts.XyzMm.Length == 3 && facts.XyzMm.All(n => n is null or >= 0) &&
            (format == "ue" || facts.Triangles is null or <= 500_000));
        Require(facts.Raw == null || facts.Raw.Length == 3 && facts.Raw.All(d => double.IsFinite(d) && d >= 0));
        Require(facts.Parts.Length <= 2048 && facts.Parts.All(p => p != null && p.Role.Length <= 48 &&
            p.Label.Length <= 512 && !p.Label.Any(char.IsControl)));
        Require((facts.Unreal != null) == (format == "ue"));
        if (facts.Unreal is { } ue)
        {
            Require(ue.Components >= 0 && ue.Tags.Count <= 128 && ue.Hard.Length + ue.Soft.Length <= 16385 &&
                ue.Meshes.Length <= ue.Hard.Length && ue.Hard.Concat(ue.Soft).All(p =>
                    !string.IsNullOrEmpty(p) && p.StartsWith('/') && !p.Any(char.IsControl)));
        }
        if (facts.Width != null || facts.Height != null)
            Require(facts.Width is > 0 and <= 16384 && facts.Height is > 0 and <= 16384 &&
                    (long)facts.Width * facts.Height <= 16777216);
        Require(preview || png.Length == 0);
        if (png.Length > 0) VerifyPng(png);
        return new(Code(facts.Status), format, Code(facts.Kind), facts.Version, facts.Unit, facts.Basis,
            facts.XyzMm, facts.Raw, facts.Triangles, facts.Instances, facts.Slots, facts.Lods, facts.Width,
            facts.Height, facts.Depth, facts.Alpha, facts.Space, facts.Parts, references, facts.Unreal,
            Code(facts.PreviewReason), png.Length == 0 ? null : png);
    }


    // Preview contract permits only freshly encoded RGB pixels, never EXIF, text, profiles or a tail.
    internal static void VerifyPng(ReadOnlySpan<byte> data)
    {
        Require(data.Length is > 32 and <= FormatInputs.PreviewLimit &&
            data.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]));
        data = data[8..];
        bool pixels = false;
        for (int n = 0; n < 512 && data.Length >= 12; n++)
        {
            int count = BinaryPrimitives.ReadInt32BigEndian(data);
            Require(count >= 0 && count <= data.Length - 12);
            var kind = data.Slice(4, 4);
            Require(System.IO.Hashing.Crc32.HashToUInt32(data.Slice(4, count + 4)) == BinaryPrimitives.ReadUInt32BigEndian(data[(8 + count)..]));
            if (n == 0)
            {
                Require(kind.SequenceEqual("IHDR"u8) && count == 13 &&
                    BinaryPrimitives.ReadInt32BigEndian(data[8..]) is > 0 and <= 512 &&
                    BinaryPrimitives.ReadInt32BigEndian(data[12..]) is > 0 and <= 512 &&
                    data.Slice(16, 5).SequenceEqual((ReadOnlySpan<byte>)[8, 2, 0, 0, 0]));
            }
            else if (kind.SequenceEqual("IDAT"u8) && count > 0) pixels = true;
            else if (kind.SequenceEqual("IEND"u8) && count == 0 && pixels && data.Length == 12) return;
            else throw new ReadFailure("invalid_format_response");
            data = data[(count + 12)..];
        }
        throw new ReadFailure("invalid_format_response");
    }
}
