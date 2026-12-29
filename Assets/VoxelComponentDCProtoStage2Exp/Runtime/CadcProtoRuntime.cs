using UnityEngine;

namespace VoxelComponentDCProtoStage2Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage2Exp");
        }
    }
}
