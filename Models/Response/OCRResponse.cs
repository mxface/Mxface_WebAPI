namespace MxfaceWebAPI.Models.Response
{
    public class OCRResponse : BiomatricBaseResponse
    {
        public float? Confidence { get; set; }
        public List<OCRPages>? OCRPages { get; set; }
    }

    public class OCRPages
    {
        public List<string>? Lines { get; set; }
    }
}
