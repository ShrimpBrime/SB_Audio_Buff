using System;

namespace SBAB
{
    internal sealed class AudioSetupStatus
    {
        internal readonly string Apo;
        internal readonly string Output;
        internal readonly string Limiter;
        internal readonly string WindowsOutput;
        internal readonly bool CanConnect;
        internal readonly bool CanCheckSignal;
        internal readonly bool CanApplyLimiter;

        internal AudioSetupStatus(bool configFound, string configError, Guid attached, Endpoint target,
            bool defaultKnown, string defaultId, string defaultName, bool limiterInstalled, bool limiterUpdated, bool limiterActive)
        {
            bool available = target != null && target.Available;
            bool attachedHere = configFound && available && attached == target.Id;
            Apo = configFound ? "Configuration loaded." : configError == null
                ? "Configuration missing. Install Equalizer APO, then click Recheck."
                : "Could not load the configuration. " + configError;

            Output = target == null ? "Select the playback device in EQ target."
                : !available ? target.Name + " · Offline. Reconnect and click Recheck."
                : !configFound ? target.Name + " · Available. Set up Equalizer APO first."
                : attachedHere ? target.Name + " · EQ connected. Run Signal check during playback."
                : attached != Guid.Empty ? target.Name + " · EQ is connected to another output. Check the status below."
                : target.Name + " · Available. Connect EQ and enable this output in Device Selector.";

            WindowsOutput = !defaultKnown ? "Windows default output could not be checked."
                : defaultId == null ? "Windows has no default playback output."
                : "Windows default · " + (defaultName ?? "another output") +
                    (available && !OutputRecall.SameEndpoint(defaultId, target.EndpointId)
                        ? ". Route the audio you want to test to the EQ target." : ".");

            Limiter = !limiterInstalled ? "Optional add-on missing. Copy SBABLimiter08.dll into the VSTPlugins folder."
                : attachedHere && limiterActive ? "Limiter applied. Gain reduction is shown in the main window."
                : limiterUpdated ? "Add-on found. Apply the −1 dBFS limiter once EQ is connected."
                : "0.7 add-on found. You can apply the −1 dBFS limiter.";

            CanConnect = configFound && available && attached == Guid.Empty;
            CanCheckSignal = attachedHere;
            CanApplyLimiter = attachedHere && (limiterInstalled || limiterActive);
        }
    }
}
