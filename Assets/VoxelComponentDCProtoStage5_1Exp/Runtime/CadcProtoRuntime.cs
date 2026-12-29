using UnityEngine;

namespace VoxelComponentDCProtoStage5_1Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage5_1Exp");
        }
    }
}
