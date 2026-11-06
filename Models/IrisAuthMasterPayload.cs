namespace MxfaceWebAPI.Models
{
    // The exact shape the ABIS master expects for Iris Auth's "data" payload (ABIS Client API
    // v2.0 §14 Verify / Authenticate 1:1) — internal only. IrisController.Auth builds this from
    // the public IrisAuthRequest; it's never bound via [FromBody] and never appears in Swagger.
    // The probe irises are matched against the templates already stored for
    // demographics.referenceId in groupName.
    public class IrisAuthMasterPayload : CommonRequest
    {
        public object SysInfo { get; set; } = new();
        public string GroupName { get; set; } = string.Empty;
        public DemographicsPayload Demographics { get; set; } = new();
        public FingerprintsPayload Irises { get; set; } = new();
    }
}
