namespace MxfaceWebAPI.Models.Response.Vehicle
{
    public class VehicleDetectResponse : BiomatricBaseResponse
    {
        public List<VehicleDetails>? Vehicles { get; set; }
    }

    public class NumberPlateResponse : BiomatricBaseResponse
    {
        public List<NumberPlateDetails>? NumberPlates { get; set; }
    }

    public class VehicleDetails
    {
        public FaceRectangle? BoundingBox { get; set; }
        public string? VehicleType { get; set; }
        public float Confidence { get; set; }
        public NumberPlateDetails? NumberPlate { get; set; }
    }

    public class NumberPlateDetails
    {
        public FaceRectangle? BoundingBox { get; set; }
        public float? Confidence { get; set; }
        public string? NumberPlateText { get; set; }
        public float? NumberPlateTextConfidence { get; set; }
        public string? Color { get; set; }
    }
}
