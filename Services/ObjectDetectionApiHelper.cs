using System.Net.Http.Json;
using System.Text.Json;
using MxfaceWebAPI.Models.ObjectDetection;

namespace MxfaceWebAPI.Services
{
    public class ObjectDetectionApiHelper : IObjectDetectionApiHelper
    {
        public const string HttpClientName = "ObjectDetection";

        private static readonly JsonSerializerOptions DeserializerOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly string _objectDetectionUrl;
        private readonly string _objectOcrUrl;

        public ObjectDetectionApiHelper(IHttpClientFactory httpClientFactory, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _objectDetectionUrl = (configuration["ObjectDetection:VehicleDetection"] ?? string.Empty).TrimEnd('/');
            _objectOcrUrl = (configuration["ObjectDetection:OCR"] ?? string.Empty).TrimEnd('/');
        }

        public Task<VehicleDetectionAPIResponse> VehicleDetect(ObjectDetectionRequest request) =>
            SendObjectDetectRequest(request, _objectDetectionUrl + "/detectVehicle");

        public Task<VehicleDetectionAPIResponse> VehicleNPDetect(ObjectDetectionRequest request) =>
            SendObjectDetectRequest(request, _objectDetectionUrl + "/detectVehicleWithNumberPlate");

        public Task<VehicleDetectionAPIResponse> NumberPlateDetect(ObjectDetectionRequest request) =>
            SendObjectDetectRequest(request, _objectDetectionUrl + "/detectNumberPlate");

        public async Task<ObjectDetectionOCRResponse> OCR(byte[] bytes, string fileName)
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(bytes), "file", fileName);

            using var response = await client.PostAsync(_objectOcrUrl + "/OCR", form).ConfigureAwait(false);
            var responseContent = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            var result = Deserialize<ObjectDetectionOCRResponse>(responseContent);
            result.code = (int)response.StatusCode;
            return result;
        }

        private async Task<VehicleDetectionAPIResponse> SendObjectDetectRequest(ObjectDetectionRequest request, string url)
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.PostAsJsonAsync(url, request).ConfigureAwait(false);
            var responseContent = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            var result = Deserialize<VehicleDetectionAPIResponse>(responseContent);
            result.code = (int)response.StatusCode;
            return result;
        }

        // The upstream services occasionally answer errors with an empty/non-JSON body; fall back to
        // an empty result carrying the raw body as the error so the controller can still map it.
        private static T Deserialize<T>(string content) where T : new()
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return new T();
            }

            try
            {
                return JsonSerializer.Deserialize<T>(content, DeserializerOptions) ?? new T();
            }
            catch (JsonException)
            {
                var fallback = new T();
                typeof(T).GetProperty("error")?.SetValue(fallback, content);
                return fallback;
            }
        }
    }
}
