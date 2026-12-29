using UnityEngine;

namespace VoxelComponentDCProtoStage9Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage9Exp");
        }
    }
}
