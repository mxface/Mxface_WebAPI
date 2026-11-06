namespace MxfaceWebAPI.Models
{
    public class FingerPrintEnrollRequest : CommonRequest
    {
        // When set, only this image is enrolled and Ver/Bio are ignored. Nullable so an empty
        // value isn't rejected by [ApiController]'s implicit-required check before Bio is read.
        public string? FingerPrint { get; set; }
        public string ExternalId { get; set; }
        public string Group { get; set; }

        // Used only when FingerPrint is empty: Ver must be "2.0" and Bio holds 1-10 fingers.
        public string? Ver { get; set; }
        public List<BioItemRequest>? Bio { get; set; }
    }
}
