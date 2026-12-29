using UnityEngine;

namespace VoxelComponentDCProtoStage5Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage5Exp");
        }
    }
}
