using Expedition.Hospital;
using System.Linq;
namespace Expedition.Tests { internal static class HospitalTripActions {
        internal static void Collect(HospitalCampaign g)
        {
            if(!g.SafeToInspect)return;
            foreach(var point in g.PointsAt(g.trip.at).ToArray()){
                g.Inspect(point.id);
                if(point.Reward)g.Claim(point.id);
            }
        }
} }
