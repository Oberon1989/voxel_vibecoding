using UnityEngine;

namespace VoxelComponentDCProtoStage5_2Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage5_2Exp");
        }
    }
}
