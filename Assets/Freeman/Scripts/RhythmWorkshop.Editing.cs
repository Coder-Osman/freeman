using System;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop
    {
        bool repairing;

        void ResetEditing()
        {
            repairing = project != null && !project.FitsHands();
        }
    }
}
