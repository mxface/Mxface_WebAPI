namespace MxfaceWebAPI.Models
{
    public class IrisSearchRequest : CommonRequest
    {
        // When set, only this image is searched and Ver/Bio are ignored. Nullable so an empty
        // value isn't rejected by [ApiController]'s implicit-required check before Bio is read.
        public string? Iris { get; set; }
        public string Group { get; set; }

        // Used only when Iris is empty: Ver must be "2.0" and Bio holds 1-2 irises.
        public string? Ver { get; set; }
        public List<BioItemRequest>? Bio { get; set; }
    }
}
