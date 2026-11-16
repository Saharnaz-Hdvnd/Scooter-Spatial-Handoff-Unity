using System.Collections.Generic;
using UnityEngine;

namespace ScooterHandoff
{
    public class ActiveTargetCueController : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public SpatialTargetAnchor[] registeredTargets;

        private void OnEnable()
        {
            if (runner != null) runner.StateChanged += Refresh;
        }

        private void Start()
        {
            Refresh();
        }

        private void OnDisable()
        {
            if (runner != null) runner.StateChanged -= Refresh;
        }

        public void Refresh()
        {
            if (runner == null || registeredTargets == null) return;
            HashSet<string> active = new HashSet<string>(runner.GetActiveTargetIds());
            for (int i = 0; i < registeredTargets.Length; i++)
            {
                SpatialTargetAnchor target = registeredTargets[i];
                if (target == null) continue;
                target.SetCueActive(runner.CurrentPhase != GuidancePhase.Complete &&
                    active.Contains(target.targetId));
            }
        }
    }
}
