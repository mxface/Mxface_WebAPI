using MxfaceWebAPI.Models.ObjectDetection;

namespace MxfaceWebAPI.Services
{
    // HTTP client for the external Object Detection (vehicle / number plate) and OCR services —
    // ported from the legacy webapi.face BiometricAPIHelper's VehicleDetect/VehicleNPDetect/
    // NumberPlateDetect/OCR methods.
    public interface IObjectDetectionApiHelper
    {
        Task<VehicleDetectionAPIResponse> VehicleDetect(ObjectDetectionRequest request);
        Task<VehicleDetectionAPIResponse> VehicleNPDetect(ObjectDetectionRequest request);
        Task<VehicleDetectionAPIResponse> NumberPlateDetect(ObjectDetectionRequest request);
        Task<ObjectDetectionOCRResponse> OCR(byte[] bytes, string fileName);
    }
}
