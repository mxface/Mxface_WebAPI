namespace MxfaceWebAPI.Models
{
    // Shared REST response for FingerPrint/Iris Auth — on success only {"matched": 0|1} is
    // returned (see BiometricControllerBase.CallAsync). Separate from the Verify responses because
    // the master's Auth result shape differs from Match's candidates-based one.
    public abstract class BiometricAuthResponse : BiomatricBaseResponse
    {
        public int? Matched { get; set; }
    }
}
