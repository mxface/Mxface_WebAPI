namespace MxfaceWebAPI.Models
{
    // One entry of the public "bio" array (request ver "2.0") on FingerPrint/Iris Enroll/Search/Auth.
    // Kept separate from the internal BioData so master-only fields (version, qty, nfiq2) never
    // appear in Swagger. Converted to BioData by Common.BioItemValidator.
    public class BioItemRequest
    {
        public string? Type { get; set; }    // [M] "Finger" or "Iris"
        public string? Format { get; set; }  // [M] e.g. "BMP", "JPEG", "PNG", "WSQ", "RAW"
        public int? Wd { get; set; }         // [O] required when Format == "RAW"
        public int? Ht { get; set; }         // [O] required when Format == "RAW"
        public string? Pos { get; set; }     // [M] e.g. "LeftThumb", "LeftEye"
        public string? Data { get; set; }    // [M] base64-encoded image
    }
}
