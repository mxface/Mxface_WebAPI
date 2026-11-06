using Microsoft.AspNetCore.Http;
using MxfaceWebAPI.Models;

namespace MxfaceWebAPI.Common
{
    // Per-modality rules for the request-ver "2.0" "bio" array. Allowed formats and positions
    // come from the ABIS Client API v2.0 doc §21 (Biometric Data Formats / Biometric Positions).
    // The doc's position table omits RightLittle — included here on purpose (agreed 2026-10-29).
    // LegacyField is the public single-image field ("fingerPrint"/"iris") named in error messages.
    public record BioModalityRules(
        string Type,
        string LegacyField,
        IReadOnlyCollection<string> Formats,
        IReadOnlyCollection<string> Positions,
        int MaxCount,
        string TooManyMessage);

    // Validates the public "bio" array and converts it to the master's bioData shape. Only used
    // when the caller sends no legacy single image (fingerPrint / iris) — then ver "2.0" is mandatory.
    public static class BioItemValidator
    {
        public const string SupportedVersion = "2.0";

        // Raster formats (BMP/JPEG/PNG/WSQ/RAW) all pair with bioData version "0" per §21.
        private const string RasterBioDataVersion = "0";

        // "JPG" is accepted from callers as an alias, but the master is always sent "JPEG".
        private static readonly string[] AllowedFormats = { "BMP", "JPEG", "JPG", "PNG", "WSQ", "RAW" };

        public static readonly BioModalityRules FingerRules = new(
            Type: "Finger",
            LegacyField: "fingerPrint",
            Formats: AllowedFormats,
            Positions: new[]
            {
                "RightThumb", "RightIndex", "RightMiddle", "RightRing", "RightLittle",
                "LeftThumb", "LeftIndex", "LeftMiddle", "LeftRing", "LeftLittle"
            },
            MaxCount: 10,
            TooManyMessage: "Maximum 10 fingerprints are allowed.");

        // TODO: LeftEye/RightEye taken from extract.proto's position comment — confirm the
        // master's exact spelling on a live Iris Enroll.
        public static readonly BioModalityRules IrisRules = new(
            Type: "Iris",
            LegacyField: "iris",
            Formats: AllowedFormats,
            Positions: new[] { "LeftEye", "RightEye" },
            MaxCount: 2,
            TooManyMessage: "Maximum 2 irises are allowed.");

        private static MasterErrorMapping BadRequest(string message) =>
            new(StatusCodes.Status400BadRequest, "errorMessage", message);

        // Returns null on success (bioData filled), otherwise the error to send back. Throws
        // FormatException for bad base64 — the callers' existing catch blocks already map it.
        public static MasterErrorMapping? TryBuild(
            string? ver, IReadOnlyList<BioItemRequest>? bio, BioModalityRules rules, out List<BioData> bioData)
        {
            bioData = new List<BioData>();

            if (ver != SupportedVersion)
            {
                return BadRequest($"Invalid version. Please pass ver as {SupportedVersion}.");
            }

            if (bio == null || bio.Count == 0)
            {
                return BadRequest($"Bio data is required when {rules.LegacyField} is not provided.");
            }

            if (bio.Count > rules.MaxCount)
            {
                return BadRequest(rules.TooManyMessage);
            }

            var seenPositions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in bio)
            {
                if (item == null)
                {
                    return BadRequest("Invalid bio item. Please pass valid bio data.");
                }
                if (string.IsNullOrWhiteSpace(item.Type))
                {
                    return BadRequest("Type is required in bio data.");
                }
                if (string.IsNullOrWhiteSpace(item.Format))
                {
                    return BadRequest("Format is required in bio data.");
                }
                if (string.IsNullOrWhiteSpace(item.Pos))
                {
                    return BadRequest("Position (pos) is required in bio data.");
                }
                if (string.IsNullOrWhiteSpace(item.Data))
                {
                    return BadRequest("Data is required in bio data.");
                }

                if (!string.Equals(item.Type.Trim(), rules.Type, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest($"Invalid type. Please pass type as {rules.Type}.");
                }

                var format = item.Format.Trim().ToUpperInvariant();
                if (!rules.Formats.Contains(format))
                {
                    return BadRequest($"Invalid format. Allowed formats: {string.Join(", ", rules.Formats)}.");
                }
                if (format == "JPG")
                {
                    format = "JPEG";
                }

                // Send the master its exact position spelling regardless of the caller's casing.
                var position = rules.Positions.FirstOrDefault(p => string.Equals(p, item.Pos.Trim(), StringComparison.OrdinalIgnoreCase));
                if (position == null)
                {
                    return BadRequest($"Invalid position. Allowed positions: {string.Join(", ", rules.Positions)}.");
                }

                if (!seenPositions.Add(position))
                {
                    return BadRequest($"Duplicate position: {position}.");
                }

                var width = item.Wd;
                var height = item.Ht;
                if (format == "RAW")
                {
                    if (width is not > 0 || height is not > 0)
                    {
                        return BadRequest("Width (wd) and height (ht) are required for RAW format.");
                    }
                    Convert.FromBase64String(item.Data);
                }
                else if (format is "BMP" or "JPEG" or "PNG")
                {
                    // Compare the declared format with the image's real header (magic bytes).
                    string detectedFormat;
                    int? detectedWidth, detectedHeight;
                    try
                    {
                        (detectedFormat, detectedWidth, detectedHeight) =
                            global::MxfaceWebAPI.CommonHelper.CommonHelper.DetectImageFormat(item.Data);
                    }
                    catch (InvalidDataException)
                    {
                        return BadRequest($"Format and image data do not match. Format is {format} but data is not a valid BMP, JPEG or PNG image.");
                    }

                    if (detectedFormat != format)
                    {
                        return BadRequest($"Format and image data do not match. Format is {format} but data is {detectedFormat}. Please provide the same type for both.");
                    }
                    width ??= detectedWidth;
                    height ??= detectedHeight;
                }
                else
                {
                    // WSQ has no header DetectImageFormat recognises — only the base64 is checked.
                    Convert.FromBase64String(item.Data);
                }

                bioData.Add(new BioData
                {
                    Format = format,
                    Version = RasterBioDataVersion,
                    Wd = width,
                    Ht = height,
                    Pos = position,
                    Data = item.Data
                });
            }

            return null;
        }
    }
}
