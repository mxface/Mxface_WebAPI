using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MxfaceWebAPI.Filters;
using MxfaceWebAPI.Models.Response;
using MxfaceWebAPI.Services;
using Helper = MxfaceWebAPI.CommonHelper.CommonHelper;

namespace MxfaceWebAPI.Controllers
{
    // Ported from legacy webapi.face OCRController. Subscription-key auth via
    // [APIAuthorizationFilter]; AllowAnonymous opts out of the global JWT policy.
    [AllowAnonymous]
    [Route("api/[controller]")]
    [ApiController]
    [ApiExplorerSettings(GroupName = "ObjectDetection")]
    public class OCRController : ControllerBase
    {
        private const long MaxFileSizeBytes = 5000000;
        private const string OperationName = "OCR";
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".JPG", ".JPEG", ".BMP", ".PNG", ".PDF"
        };

        private readonly ILogger<OCRController> _logger;
        private readonly IEmailService _emailService;
        private readonly IObjectDetectionApiHelper _objectDetectionApiHelper;

        public OCRController(
            ILogger<OCRController> logger,
            IEmailService emailService,
            IObjectDetectionApiHelper objectDetectionApiHelper)
        {
            _logger = logger;
            _emailService = emailService;
            _objectDetectionApiHelper = objectDetectionApiHelper;
        }

        #region OCRText
        /// <summary>
        /// Extracts text from an uploaded image or PDF (max 5 MB; .JPG, .JPEG, .BMP, .PNG, .PDF).
        /// </summary>
        [APIAuthorizationFilter]
        [Route("OCRText", Name = "OCRText")]
        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<OCRResponse> OCRText(IFormFile file)
        {
            var response = new OCRResponse();
            if (file == null)
            {
                response.ErrorMessage = Helper.OCRFileValidation;
                response.Code = 400;
                return response;
            }
            if (file.Length > MaxFileSizeBytes)
            {
                response.ErrorMessage = Helper.OCRFileSizeValidation;
                response.Code = 400;
                return response;
            }
            if (!AllowedExtensions.Contains(Path.GetExtension(file.FileName)))
            {
                response.ErrorMessage = Helper.OCRFileValidation;
                response.Code = 400;
                return response;
            }

            try
            {
                byte[] fileContent;
                using (var memoryStream = new MemoryStream())
                {
                    await file.CopyToAsync(memoryStream).ConfigureAwait(false);
                    fileContent = memoryStream.ToArray();
                }

                var ocrResult = await _objectDetectionApiHelper.OCR(fileContent, file.FileName).ConfigureAwait(false);
                if (ocrResult.code == 200)
                {
                    response.OCRPages = (ocrResult.OCR?.Pages ?? new())
                        .Select(p => new OCRPages { Lines = p.Lines })
                        .ToList();
                    response.Confidence = ocrResult.OCR_Confidence;
                }
                else
                {
                    response.Code = ocrResult.code;
                    if (ocrResult.error != null && ocrResult.error.Contains("Invalid Base64"))
                    {
                        response.ErrorMessage = Helper.InvalidBase64;
                    }
                    else if (ocrResult.code == 500)
                    {
                        response.ErrorMessage = Helper.UnHandledException;
                        await _emailService.ExceptionMailSend(OperationName, new Exception(ocrResult.error)).ConfigureAwait(false);
                    }
                    else
                    {
                        response.ErrorMessage = ocrResult.error;
                    }
                }
            }
            catch (Exception ex)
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
            return response;
        }
        #endregion
    }
}
