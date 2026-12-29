using UnityEngine;

namespace VoxelComponentDCProtoStage1Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage1Exp");
        }
    }
}
