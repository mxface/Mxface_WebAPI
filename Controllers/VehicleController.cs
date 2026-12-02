using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MxfaceWebAPI.Filters;
using MxfaceWebAPI.Models.ObjectDetection;
using MxfaceWebAPI.Models.Request.Vehicle;
using MxfaceWebAPI.Models.Response;
using MxfaceWebAPI.Models.Response.Vehicle;
using MxfaceWebAPI.Services;
using Helper = MxfaceWebAPI.CommonHelper.CommonHelper;

namespace MxfaceWebAPI.Controllers
{
    // Ported from legacy webapi.face VehicleController. Subscription-key auth via
    // [APIAuthorizationFilter]; AllowAnonymous opts out of the global JWT policy.
    [AllowAnonymous]
    [Route("api/[controller]")]
    [ApiController]
    [ApiExplorerSettings(GroupName = "ObjectDetection")]
    public class VehicleController : ControllerBase
    {
        private const string InvalidRequestMessage = "Invalid request. Please pass valid json with all required parameters.";
        private const string OperationName = "Vehicle Detection";

        private readonly ILogger<VehicleController> _logger;
        private readonly IEmailService _emailService;
        private readonly IObjectDetectionApiHelper _objectDetectionApiHelper;

        public VehicleController(
            ILogger<VehicleController> logger,
            IEmailService emailService,
            IObjectDetectionApiHelper objectDetectionApiHelper)
        {
            _logger = logger;
            _emailService = emailService;
            _objectDetectionApiHelper = objectDetectionApiHelper;
        }

        #region VehicleDetect
        /// <summary>
        /// Detects vehicles in an image and returns each vehicle's type, confidence and bounding box.
        /// </summary>
        [APIAuthorizationFilter]
        [Route("VehicleDetect", Name = "VehicleDetect")]
        [HttpPost]
        public async Task<VehicleDetectResponse> VehicleDetect([FromBody] VehicleDetectRequest request)
        {
            var response = new VehicleDetectResponse();
            if (request == null || string.IsNullOrEmpty(request.encoded_image))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = 400;
                return response;
            }

            try
            {
                var apiResponse = await _objectDetectionApiHelper.VehicleDetect(new ObjectDetectionRequest
                {
                    image = request.encoded_image
                }).ConfigureAwait(false);

                if (apiResponse.code == 200)
                {
                    response.Vehicles = (apiResponse.Vehicles ?? new List<VehicleDetailAPIResponse>())
                        .Select(p => new VehicleDetails
                        {
                            VehicleType = p.Type,
                            Confidence = p.Vehi_Confidence,
                            BoundingBox = ToRectangle(p.Vehi_Bbox)
                        })
                        .ToList();
                }
                else
                {
                    await MapErrorAsync(response, apiResponse.code, apiResponse.error).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                await HandleExceptionAsync(response, ex).ConfigureAwait(false);
            }
            return response;
        }
        #endregion

        #region VehicleNPDetect
        /// <summary>
        /// Detects vehicles in an image along with their number plate (bounding box, text and confidence).
        /// </summary>
        [APIAuthorizationFilter]
        [Route("VehicleNPDetect", Name = "VehicleNPDetect")]
        [HttpPost]
        public async Task<VehicleDetectResponse> VehicleNPDetect([FromBody] VehicleDetectRequest request)
        {
            var response = new VehicleDetectResponse();
            if (request == null || string.IsNullOrEmpty(request.encoded_image))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = 400;
                return response;
            }

            try
            {
                var apiResponse = await _objectDetectionApiHelper.VehicleNPDetect(new ObjectDetectionRequest
                {
                    image = request.encoded_image
                }).ConfigureAwait(false);

                if (apiResponse.code == 200)
                {
                    response.Vehicles = (apiResponse.Vehicles ?? new List<VehicleDetailAPIResponse>())
                        .Select(p =>
                        {
                            var vehicle = new VehicleDetails
                            {
                                VehicleType = p.Type,
                                Confidence = p.Vehi_Confidence,
                                BoundingBox = ToRectangle(p.Vehi_Bbox)
                            };
                            if (p.NumberPlate == "Yes")
                            {
                                vehicle.NumberPlate = new NumberPlateDetails
                                {
                                    BoundingBox = ToRectangle(p.NP_Bbox),
                                    Confidence = p.NP_Confidence,
                                    NumberPlateText = p.NP_OCR,
                                    NumberPlateTextConfidence = p.OCR_Confidence
                                };
                            }
                            return vehicle;
                        })
                        .ToList();
                }
                else
                {
                    await MapErrorAsync(response, apiResponse.code, apiResponse.error).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                await HandleExceptionAsync(response, ex).ConfigureAwait(false);
            }
            return response;
        }
        #endregion

        #region NumberPlateDetect
        /// <summary>
        /// Detects number plates in an image and returns each plate's bounding box, text, confidence and color.
        /// </summary>
        [APIAuthorizationFilter]
        [Route("NumberPlateDetect", Name = "NumberPlateDetect")]
        [HttpPost]
        public async Task<NumberPlateResponse> NumberPlateDetect([FromBody] VehicleDetectRequest request)
        {
            var response = new NumberPlateResponse();
            if (request == null || string.IsNullOrEmpty(request.encoded_image))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = 400;
                return response;
            }

            try
            {
                var apiResponse = await _objectDetectionApiHelper.NumberPlateDetect(new ObjectDetectionRequest
                {
                    image = request.encoded_image
                }).ConfigureAwait(false);

                if (apiResponse.code == 200)
                {
                    response.NumberPlates = (apiResponse.Vehicles ?? new List<VehicleDetailAPIResponse>())
                        .Select(p => new NumberPlateDetails
                        {
                            Confidence = p.NP_Confidence,
                            BoundingBox = ToRectangle(p.NP_Bbox),
                            NumberPlateTextConfidence = p.OCR_Confidence,
                            NumberPlateText = p.NP_OCR,
                            Color = p.NP_Color
                        })
                        .ToList();
                }
                else
                {
                    await MapErrorAsync(response, apiResponse.code, apiResponse.error).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                await HandleExceptionAsync(response, ex).ConfigureAwait(false);
            }
            return response;
        }
        #endregion

        // Upstream returns xmin/ymin/xmax/ymax; the public contract is x/y/width/height.
        private static FaceRectangle? ToRectangle(ObjectDetectionBoundingBox? box) =>
            box == null
                ? null
                : new FaceRectangle
                {
                    x = box.xmin,
                    y = box.ymin,
                    height = box.ymax - box.ymin,
                    width = box.xmax - box.xmin
                };

        private async Task MapErrorAsync(Models.BiomatricBaseResponse response, int? code, string? error)
        {
            response.Code = code;
            if (error != null && error.Contains("Invalid Base64"))
            {
                response.ErrorMessage = Helper.InvalidBase64;
            }
            else if (code == 500)
            {
                await _emailService.ExceptionMailSend(OperationName, new Exception(error)).ConfigureAwait(false);
                response.ErrorMessage = Helper.UnHandledException;
            }
            else
            {
                response.ErrorMessage = error;
            }
        }

        private async Task HandleExceptionAsync(Models.BiomatricBaseResponse response, Exception ex)
        {
            _logger.LogError(ex, OperationName);
            try
            {
                await _emailService.ExceptionMailSend(OperationName, ex).ConfigureAwait(false);
            }
            catch (Exception emailEx)
            {
                _logger.LogError(emailEx, "Failed to send exception alert email for {Operation}", OperationName);
            }
            response.ErrorMessage = Helper.GeneralErrorMessage;
            response.Code = 500;
        }
    }
}
