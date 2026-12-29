using UnityEngine;

namespace VoxelComponentDCProtoStage4Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage4Exp");
        }
    }
}
