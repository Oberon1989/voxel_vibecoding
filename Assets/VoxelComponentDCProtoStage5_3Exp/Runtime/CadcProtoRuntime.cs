using UnityEngine;

namespace VoxelComponentDCProtoStage5_3Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage5_3Exp");
        }
    }
}
