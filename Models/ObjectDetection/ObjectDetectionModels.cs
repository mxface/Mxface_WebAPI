namespace MxfaceWebAPI.Models.ObjectDetection
{
    // Wire models for the external Object Detection (vehicle / number plate) and OCR services.
    // Property names match those services' JSON exactly (deserialized case-insensitively).

    public class ObjectDetectionRequest
    {
        public string image { get; set; } = string.Empty;
    }

    public class ObjectDetectionBoundingBox
    {
        public int xmax { get; set; }
        public int xmin { get; set; }
        public int ymax { get; set; }
        public int ymin { get; set; }
    }

    public class VehicleDetailAPIResponse
    {
        public string? Type { get; set; }
        public float Vehi_Confidence { get; set; }
        public ObjectDetectionBoundingBox? Vehi_Bbox { get; set; }
        public ObjectDetectionBoundingBox? NP_Bbox { get; set; }
        public float NP_Confidence { get; set; }
        public string? NumberPlate { get; set; }
        public string? NP_OCR { get; set; }
        public float OCR_Confidence { get; set; }
        public string? NP_Color { get; set; }
    }

    public class VehicleDetectionAPIResponse
    {
        public List<VehicleDetailAPIResponse>? Vehicles { get; set; }
        public string? error { get; set; }
        public int? code { get; set; }
    }

    public class ObjectDetectionOCRResponse
    {
        public float OCR_Confidence { get; set; }
        public ObjectDetectionOCR? OCR { get; set; }
        public string? error { get; set; }
        public int? code { get; set; }
    }

    public class ObjectDetectionOCR
    {
        public List<ObjectDetectionOCRPages>? Pages { get; set; }
    }

    public class ObjectDetectionOCRPages
    {
        public List<string>? Lines { get; set; }
    }
}
