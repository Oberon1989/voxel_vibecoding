using UnityEngine;

namespace VoxelComponentDCProtoStage3Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage3Exp");
        }
    }
}
