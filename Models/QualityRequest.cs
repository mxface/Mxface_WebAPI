using System.Text.Json.Serialization;

namespace MxfaceWebAPI.Models
{
    public class QualityRequest
    {
        [JsonPropertyName("encoded_image")]
        public string EncodedImage { get; set; }

        // int? like the other Face APIs (CommonProperty) — out-of-Int32 values fail model binding with 400.
        public int? MinimumDistanceBetweenEyeThreshold { get; set; }

        public bool? Attributes { get; set; }
    }
}
