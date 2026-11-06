namespace MxfaceWebAPI.Models
{
    // The exact shape the ABIS master expects for FingerPrint Auth's "data" payload (ABIS Client
    // API v2.0 §14 Verify / Authenticate 1:1) — internal only. FingerPrintController.Auth builds
    // this from the public FingerPrintAuthRequest; it's never bound via [FromBody] and never
    // appears in Swagger. The probe fingers are matched against the templates already stored for
    // demographics.referenceId in groupName.
    public class FingerPrintAuthMasterPayload : CommonRequest
    {
        public object SysInfo { get; set; } = new();
        public string GroupName { get; set; } = string.Empty;
        public DemographicsPayload Demographics { get; set; } = new();
        public FingerprintsPayload Fingerprints { get; set; } = new();
    }
}
