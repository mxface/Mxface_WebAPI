using Google.Protobuf;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MxfaceWebAPI.Common;
using MxfaceWebAPI.Data;
using MxfaceWebAPI.Filters;
using MxfaceWebAPI.Grpc;
using MxfaceWebAPI.Grpc.AbisClient;
using MxfaceWebAPI.Models;
using AnalyzeImage = MxfaceWebAPI.Grpc.Extract.AnalyzeImage;
using FeatureFlags = MxfaceWebAPI.Grpc.Extract.FeatureFlags;

namespace MxfaceWebAPI.Controllers
{
    // Subscription-key auth (via [APIAuthorizationFilter] on each action) gates these endpoints,
    // not the global JWT policy — AllowAnonymous opts out of that so the filter is what runs.
    [AllowAnonymous]
    [Route("api/[controller]")]
    [ApiController]
    [ApiExplorerSettings(GroupName = "FingerPrint API")]
    public class FingerPrintController : BiometricControllerBase
    {
        // TODO: confirm the real mode value the master uses for each FingerPrint operation — see
        // FaceController.QualityCheckMode for the same open question on the Face side.
        private const int VerifyMode = 0;
        private const int EnrollMode = 0;
        private const int SearchMode = 0;
        private const int DeleteMode = 0;
        private const int LivenessMode = 0;
        private const int AuthMode = 0;
        private const int FinagerModality = 1;

        // TODO: same unconfirmed-placeholder caveat as FaceController's BioFormat/BioPosition codes —
        // neither abis_client.proto nor extract.proto defines what these integers mean beyond
        // BioModality (see CLAUDE.md "Known placeholder/unconfirmed values").
        private const int FingerPosition = 0;
        private static int MapBioFormatCode(string format) => format switch
        {
            "BMP" => 13,
            "JPEG" => 14,
            "PNG" => 15,
            _ => throw new InvalidDataException($"Unsupported image format for BioAnalyze: {format}")
        };

        // Per the official ABIS Client API v2.0 reference doc's Biometric Data Formats table
        // (§21): format="BMP" pairs with version="0" — "2005"/"2011" only apply to the ISO
        // FIR/IIR/FID record formats, not raster formats like BMP/RAW/JPEG/PNG/WSQ.
        private const string BmpBioDataVersion = "0";

        // REST error-contract text for a missing/invalid required field, per the documented
        // condition -> HTTP code -> field -> message table.
        private const string InvalidRequestMessage = "Invalid request. Please pass valid json with all required parameters.";

        private readonly ClientApiService.ClientApiServiceClient _clientApiClient;

        #region For Refrence Call
        public FingerPrintController(
            ClientApiService.ClientApiServiceClient clientApiClient,
            IClientApiEnvelopeFactory envelopeFactory,
            IConfiguration configuration,
            IPostgresHelper postgresHelper,
            ILogger<FingerPrintController> logger)
            : base(envelopeFactory, configuration, postgresHelper, logger)
        {
            _clientApiClient = clientApiClient;
        }
        #endregion

        // Enroll/Search input rule: a legacy single image (fingerPrint) is used as-is and Ver/Bio
        // are ignored; only when fingerPrint is empty is the Bio array used, with Ver "2.0"
        // mandatory and up to 10 fingers (see BioItemValidator.FingerRules).
        private static MasterErrorMapping? BuildFingerBioData(string? fingerPrint, string? ver, List<BioItemRequest>? bio, out List<BioData> bioData)
        {
            if (!string.IsNullOrEmpty(fingerPrint))
            {
                var (format, width, height) = global::MxfaceWebAPI.CommonHelper.CommonHelper.DetectImageFormat(fingerPrint);
                bioData = new List<BioData>
                {
                    new BioData { Format = format, Version = BmpBioDataVersion, Wd = width, Ht = height, Data = fingerPrint }
                };
                return null;
            }

            return BioItemValidator.TryBuild(ver, bio, BioItemValidator.FingerRules, out bioData);
        }

        private TResponse BioErrorResponse<TResponse>(MasterErrorMapping error) where TResponse : BiomatricBaseResponse, new()
        {
            Response.StatusCode = error.HttpStatus;
            var response = new TResponse { Code = error.HttpStatus };
            if (error.Field == "message")
            {
                response.Message = error.Message;
            }
            else
            {
                response.ErrorMessage = error.Message;
            }
            return response;
        }

        #region fingerprint Verify
        /// <summary>
        /// Compares two fingerprint images and reports whether they belong to the same person (1:1 match).
        /// </summary>
        /// <param name="request">The two fingerprint images to compare.</param>
        /// <returns>The matching score and whether the pair is considered a match.</returns>
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [APIAuthorizationFilter]
        [Route("Verify", Name = "VerifyFingerPrint")]
        [HttpPost]
        public Task<VerifyFingerPrintsResponse> Verify([FromBody] VerifyFingerPrintsRequest request)
        {
            VerifyFingerPrintsResponse response = new VerifyFingerPrintsResponse();

            if (request == null || string.IsNullOrEmpty(request.FingerPrint1) || string.IsNullOrEmpty(request.FingerPrint2))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = BiometricResponseCode.BadRequest;
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(response);
            }

            try
            {
                var (format1,width1, height1) = global::MxfaceWebAPI.CommonHelper.CommonHelper.DetectImageFormat(request.FingerPrint1);
                var (format2,width2, height2) = global::MxfaceWebAPI.CommonHelper.CommonHelper.DetectImageFormat(request.FingerPrint2);
                var masterPayload = new FingerPrintVerifyMasterPayload
                {
                    Probe = new FingerprintProbeGalleryPayload
                    {
                        Fingerprints = new FingerprintsPayload
                        {
                            BioData = new List<BioData>
                            {
                                new BioData { Format = format1, Version = BmpBioDataVersion, Wd = width1, Ht = height1, Data = request.FingerPrint1 }
                            }
                        }
                    },
                    Gallery = new FingerprintProbeGalleryPayload
                    {
                        Fingerprints = new FingerprintsPayload
                        {
                            BioData = new List<BioData>
                            {
                                new BioData { Format = format2, Version = BmpBioDataVersion, Wd = width2, Ht = height2, Data = request.FingerPrint2 }
                            }
                        }
                    }
                };

                return CallAsync<VerifyFingerPrintsResponse>(
                    VerifyMode, masterPayload, (r, o) => _clientApiClient.MatchAsync(r, o).ResponseAsync, nameof(Verify),
                    BiometricFeatureType.FingerPrintVerify);
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "{Operation} received invalid base64 data", nameof(Verify));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new VerifyFingerPrintsResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "The input is not a valid Base-64 string."
                });
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "{Operation} received a non-BMP or malformed image", nameof(Verify));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new VerifyFingerPrintsResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "Not valid biometric data or invalid format."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Operation} failed unexpectedly", nameof(Verify));
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                return EmailAndReturnAsync("FingerPrint_Verify", ex, new VerifyFingerPrintsResponse
                {
                    Code = BiometricResponseCode.ServiceUnavailable,
                    ErrorMessage = "Something went wrong, please try again later"
                });
            }
        }
        #endregion

        #region fingerprint Enroll
        /// <summary>
        /// Enrolls a fingerprint template against an existing identity for later search/verification.
        /// </summary>
        /// <param name="request">The identity to enroll against and the fingerprint image(s) to store.</param>
        /// <returns>The enrolled identity id.</returns>
        [HttpPost]
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [Route("Enroll", Name = "EnrollFingerPrint")]
        [APIAuthorizationFilter]
        public Task<BiometricEnrollResponse> Enroll([FromBody] FingerPrintEnrollRequest request)
        {
            BiometricEnrollResponse response = new BiometricEnrollResponse();
            try
            {
                if (request == null || string.IsNullOrEmpty(request.ExternalId) || string.IsNullOrEmpty(request.Group))
                {
                    response.ErrorMessage = InvalidRequestMessage;
                    response.Code = BiometricResponseCode.BadRequest;
                    Response.StatusCode = BiometricResponseCode.BadRequest;
                    return Task.FromResult(response);
                }

                var bioError = BuildFingerBioData(request.FingerPrint, request.Ver, request.Bio, out var bioData);
                if (bioError != null)
                {
                    return Task.FromResult(BioErrorResponse<BiometricEnrollResponse>(bioError));
                }

                // The master's real Enroll schema has no identity field of its own — it echoes
                // back request.ExternalId (sent as demographics.referenceId) inside the response's
                // "data.referenceId", which BiometricEnrollResponse.IdentityId maps to.
                var masterPayload = new FingerPrintEnrollMasterPayload
                {
                    GroupName = request.Group,
                    Demographics = new DemographicsPayload { ReferenceId = request.ExternalId },
                    Fingerprints = new FingerprintsPayload { BioData = bioData }
                };

                return CallAsync<BiometricEnrollResponse>(
                    EnrollMode, masterPayload, (r, o) => _clientApiClient.EnrolAsync(r, o).ResponseAsync, nameof(Enroll),
                    BiometricFeatureType.FingerPrintEnroll,
                    // referenceId already has an identity (e.g. Face enrolled first for the same
                    // referenceId) — retry via Update to add/replace the Finger modality instead
                    // of surfacing the rejection.
                    shouldRetryWithFallback: MasterErrorMapper.IsAlreadyEnrolledError,
                    fallbackGrpcCall: (r, o) => _clientApiClient.UpdateAsync(r, o).ResponseAsync);
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "{Operation} received invalid base64 data", nameof(Enroll));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new BiometricEnrollResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "The input is not a valid Base-64 string."
                });
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "{Operation} received a non-BMP or malformed image", nameof(Enroll));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new BiometricEnrollResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "Not valid biometric data or invalid format."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Operation} failed unexpectedly", nameof(Enroll));
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                return EmailAndReturnAsync("FingerPrint_Enroll", ex, new BiometricEnrollResponse
                {
                    Code = BiometricResponseCode.ServiceUnavailable,
                    ErrorMessage = "Something went wrong, please try again later"
                });
            }
        }
        #endregion

        #region fingerprint Search
        /// <summary>
        /// Searches a fingerprint image against enrolled identities (1:N identification).
        /// </summary>
        /// <param name="request">The fingerprint image to search with, optionally scoped to a group.</param>
        /// <returns>The best-matching identity, if any, and its matching score.</returns>
        [HttpPost]
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [Route("Search", Name = "SearchFingerPrint")]
        [APIAuthorizationFilter]
        public Task<BiometricSearchResponse> Search([FromBody] FingerPrintSearchRequest request)
        {
            BiometricSearchResponse response = new BiometricSearchResponse();

            if (request == null || string.IsNullOrEmpty(request.Group))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = BiometricResponseCode.BadRequest;
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(response);
            }

            try
            {
                var bioError = BuildFingerBioData(request.FingerPrint, request.Ver, request.Bio, out var bioData);
                if (bioError != null)
                {
                    return Task.FromResult(BioErrorResponse<BiometricSearchResponse>(bioError));
                }

                var masterPayload = new FingerPrintSearchMasterPayload
                {
                    GroupName = request.Group,
                    Fingerprints = new FingerprintsPayload { BioData = bioData }
                };

                return CallAsync<BiometricSearchResponse>(
                    SearchMode, masterPayload, (r, o) => _clientApiClient.IdentifyAsync(r, o).ResponseAsync, nameof(Search),
                    BiometricFeatureType.FingerPrintSearch);
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "{Operation} received invalid base64 data", nameof(Search));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new BiometricSearchResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "The input is not a valid Base-64 string."
                });
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "{Operation} received a non-BMP or malformed image", nameof(Search));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new BiometricSearchResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "Not valid biometric data or invalid format."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Operation} failed unexpectedly", nameof(Search));
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                return EmailAndReturnAsync("FingerPrint_Search", ex, new BiometricSearchResponse
                {
                    Code = BiometricResponseCode.ServiceUnavailable,
                    ErrorMessage = "Something went wrong, please try again later"
                });
            }
        }
        #endregion

        #region fingerprint Auth
        /// <summary>
        /// Checks fingerprint image(s) against the templates already enrolled for an identity in a group (1:1 authentication).
        /// </summary>
        /// <param name="request">The identity and group to check against, and the fingerprint image(s) to check.</param>
        /// <returns>Whether the fingerprint(s) match the enrolled identity.</returns>
        [HttpPost]
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [Route("Auth", Name = "AuthFingerPrint")]
        [APIAuthorizationFilter]
        public Task<FingerPrintAuthResponse> Auth([FromBody] FingerPrintAuthRequest request)
        {
            FingerPrintAuthResponse response = new FingerPrintAuthResponse();

            if (request == null || string.IsNullOrEmpty(request.ExternalId) || string.IsNullOrEmpty(request.Group))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = BiometricResponseCode.BadRequest;
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(response);
            }

            try
            {
                var bioError = BuildFingerBioData(request.FingerPrint, request.Ver, request.Bio, out var bioData);
                if (bioError != null)
                {
                    return Task.FromResult(BioErrorResponse<FingerPrintAuthResponse>(bioError));
                }

                var masterPayload = new FingerPrintAuthMasterPayload
                {
                    GroupName = request.Group,
                    Demographics = new DemographicsPayload { ReferenceId = request.ExternalId },
                    Fingerprints = new FingerprintsPayload { BioData = bioData }
                };

                // Success (match or no-match) -> {"matched": 0|1}, see CallAsync's
                // BiometricAuthResponse branch; unknown externalId (ec -1020) -> 400
                // "External Id Not found" via MasterErrorMapper.
                return CallAsync<FingerPrintAuthResponse>(
                    AuthMode, masterPayload, (r, o) => _clientApiClient.AuthAsync(r, o).ResponseAsync, nameof(Auth),
                    BiometricFeatureType.FingerPrintAuth);
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "{Operation} received invalid base64 data", nameof(Auth));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new FingerPrintAuthResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "The input is not a valid Base-64 string."
                });
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "{Operation} received a non-BMP or malformed image", nameof(Auth));
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(new FingerPrintAuthResponse
                {
                    Code = BiometricResponseCode.BadRequest,
                    Message = "Not valid biometric data or invalid format."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Operation} failed unexpectedly", nameof(Auth));
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                return EmailAndReturnAsync("FingerPrint_Auth", ex, new FingerPrintAuthResponse
                {
                    Code = BiometricResponseCode.ServiceUnavailable,
                    ErrorMessage = "Something went wrong, please try again later"
                });
            }
        }
        #endregion

        #region fingerprint Delete
        /// <summary>
        /// Deletes the enrolled fingerprint template for an identity.
        /// </summary>
        /// <param name="request">The identity whose enrolled fingerprint template should be removed.</param>
        /// <returns>Whether the delete succeeded.</returns>
        [HttpPost]
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [Route("Delete", Name = "DeleteFingerPrint")]
        [APIAuthorizationFilter]
        public Task<BiomatricBaseResponse> Delete([FromBody] FingerPrintDeleteRequest request)
        {
            BiomatricBaseResponse response = new BiomatricBaseResponse();

            if (request == null || string.IsNullOrEmpty(request.ExternalId) || string.IsNullOrEmpty(request.Group))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = BiometricResponseCode.BadRequest;
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return Task.FromResult(response);
            }

            try
            {
                var masterPayload = new DeleteMasterPayload
                {
                    GroupName = request.Group,
                    ReferenceIds = new List<string> { request.ExternalId }
                };

                return CallAsync<BiomatricBaseResponse>(
                    DeleteMode, masterPayload, (r, o) => _clientApiClient.DeleteAsync(r, o).ResponseAsync, nameof(Delete),
                    BiometricFeatureType.FingerPrintDelete);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Operation} failed unexpectedly", nameof(Delete));
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                return EmailAndReturnAsync("FingerPrint_Delete", ex, new BiomatricBaseResponse
                {
                    Code = BiometricResponseCode.ServiceUnavailable,
                    ErrorMessage = "Something went wrong, please try again later"
                });
            }
        }
        #endregion

        #region fingerprint Liveness
        /// <summary>
        /// Checks whether a submitted fingerprint image is from a live person rather than a spoof (anti-spoofing).
        /// </summary>
        /// <param name="request">The fingerprint image to run the liveness check against.</param>
        /// <returns>Whether the image is considered live, and the liveness score.</returns>
        [HttpPost]
        [ApiExplorerSettings(GroupName = "BiometricAPI")]
        [Route("Liveness", Name = "CheckFingerPrintLiveness")]
        [APIAuthorizationFilter]
        public async Task<FingerprintLivenessResponse> Liveness([FromBody] FingerprintLivenessRequest request)
        {
            var response = new FingerprintLivenessResponse();

            if (request == null || string.IsNullOrEmpty(request.FingerPrintData))
            {
                response.ErrorMessage = InvalidRequestMessage;
                response.Code = BiometricResponseCode.BadRequest;
                Response.StatusCode = BiometricResponseCode.BadRequest;
                return response;
            }

            var requestTimestamp = DateTime.UtcNow;
            var clientId = ResolvedClientId ?? 0;
            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
            var reqId = Guid.NewGuid().ToString();
            var requestPayloadJson = string.Empty;

            // Liveness calls BioAnalyzeAsync directly rather than through CallAsync (BioAnalyze is
            // its own RPC, not the generic ClientApiRequest envelope), so it never hit the one
            // place that writes faceclient_db.transactions — this local function reuses the same
            // safe LogTransactionSafeAsync helper CallAsync itself uses.
            async Task LogLivenessTransactionAsync(string responsePayload, string error, string errorPoint) =>
                await LogTransactionSafeAsync(new TransactionLogEntry
                {
                    ClientId = clientId,
                    ReqId = Truncate(reqId, 36),
                    RequestPayload = requestPayloadJson,
                    RequestTimestamp = requestTimestamp,
                    ResponsePayload = responsePayload,
                    Error = Truncate(error, 10),
                    ResponseTimestamp = DateTime.UtcNow,
                    ErrorPoint = errorPoint,
                    FeatureType = BiometricFeatureType.FingerPrintLiveness,
                    QuotaCount = 1,
                    ClientIp = Truncate(clientIp, 50),
                    CreatedBy = clientId
                });

            try
            {
                // Same BioAnalyze RPC as Quality (see that action's comment for why — it's a
                // directly-typed RPC, not the generic ClientApiRequest envelope), with
                // FeatureFlags.Liveness instead of Quality.
                var (format, width, height) = global::MxfaceWebAPI.CommonHelper.CommonHelper.DetectImageFormat(request.FingerPrintData);
                var imageBytes = Convert.FromBase64String(request.FingerPrintData);

                var analyzeImage = new AnalyzeImage
                {
                    Data = ByteString.CopyFrom(imageBytes),
                    Format = MapBioFormatCode(format),
                    Position = FingerPosition,
                    Width = width ?? 0,
                    Height = height ?? 0
                };

                var bioAnalyzeRequest = new BioAnalyzeRequest
                {
                    SubscriptionKey = Request.Headers["subscriptionkey"].ToString(),
                    ReqId = reqId,
                    Modalities =
                    {
                        new ModalityInput
                        {
                            Modality = FinagerModality,
                            Images = { analyzeImage },
                            Features = new FeatureFlags { Liveness = request.DetectLiveness, Quality = true }
                        }
                    }
                };
                requestPayloadJson = JsonFormatter.Default.Format(bioAnalyzeRequest);

                var grpcResponse = await _clientApiClient.BioAnalyzeAsync(bioAnalyzeRequest);
                var responseJson = JsonFormatter.Default.Format(grpcResponse);

                if (grpcResponse.Ec != 0)
                {
                    _logger.LogError("BioAnalyze (Liveness) rejected: ec={Ec} em={Em}", grpcResponse.Ec, grpcResponse.Em);
                    response.Code = BiometricResponseCode.ServiceUnavailable;
                    response.ErrorMessage = grpcResponse.Em;
                    Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                    await LogLivenessTransactionAsync(responseJson, grpcResponse.Ec.ToString(), "MASTER");
                    return response;
                }

                var modalityResult = grpcResponse.Results.FirstOrDefault();
                if (modalityResult == null || modalityResult.Ec != 0 || modalityResult.Fingers.Count == 0)
                {
                    _logger.LogError("BioAnalyze (Liveness) returned no usable fingerprint result (modality ec={Ec})", modalityResult?.Ec);
                    response.Code = BiometricResponseCode.ServiceUnavailable;
                    response.ErrorMessage = "Fingerprint liveness could not be determined.";
                    Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                    await LogLivenessTransactionAsync(responseJson, modalityResult?.Ec.ToString() ?? "MODALITY", "MASTER");
                    return response;
                }

                var fingerResult = modalityResult.Fingers[0];
                response.ExtractedQuality = fingerResult.Quality;

                if (!request.DetectLiveness)
                {
                    // Liveness wasn't requested at all (FeatureFlags.Liveness = request.DetectLiveness
                    // above), so fingerResult.Liveness being unset here is expected, not an error.
                    response.BiometricStatus = fingerResult.Ec != 0 ? $"Error({fingerResult.Ec})" : "Ok";
                    response.Message = "Liveness score not available.";
                }
                else
                {
                    if (fingerResult.Liveness == null)
                    {
                        _logger.LogError("BioAnalyze (Liveness) returned a fingerprint with no Liveness result populated");
                        response.Code = BiometricResponseCode.ServiceUnavailable;
                        response.ErrorMessage = "Fingerprint liveness could not be determined.";
                        Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                        await LogLivenessTransactionAsync(responseJson, "NO_LIVENESS", "MASTER");
                        return response;
                    }

                    // TODO: ALiveness.Score (extract.proto) is an unscaled int32 — same 0-100 vs 0-1
                    // assumption flagged on FaceController.Liveness, pending ABIS/master confirmation.
                    response.IsLive = fingerResult.Liveness.Live;
                    response.LivenessScore = fingerResult.Liveness.Score;
                    response.ExtractedQuality = fingerResult.Quality;
                    response.BiometricStatus = fingerResult.Ec != 0 ? $"Error({fingerResult.Ec})" : "Ok";
                    response.Message = fingerResult.Ec != 0 ? "Live finger" : "Not live finger";
                }

                response.Code = BiometricResponseCode.Success;
                await LogLivenessTransactionAsync(responseJson, string.Empty, string.Empty);
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC BioAnalyze (Liveness) call failed");
                await SendExceptionEmailAsync("FingerPrint_Liveness", ex).ConfigureAwait(true);
                response.Code = BiometricResponseCode.ServiceUnavailable;
                response.ErrorMessage = "Fingerprint liveness service is unavailable.";
                Response.StatusCode = BiometricResponseCode.ServiceUnavailable;
                await LogLivenessTransactionAsync("{}", ex.StatusCode.ToString(), "GRPC");
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "Liveness received invalid base64 data");
                response.Code = BiometricResponseCode.BadRequest;
                response.ErrorMessage = global::MxfaceWebAPI.CommonHelper.CommonHelper.InvalidBase64;
                Response.StatusCode = BiometricResponseCode.BadRequest;
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "Liveness received an unrecognized or malformed image");
                response.Code = BiometricResponseCode.BadRequest;
                response.ErrorMessage = global::MxfaceWebAPI.CommonHelper.CommonHelper.InvalidImage;
                Response.StatusCode = BiometricResponseCode.BadRequest;
            }
            return response;
        }
        #endregion
    }
}
