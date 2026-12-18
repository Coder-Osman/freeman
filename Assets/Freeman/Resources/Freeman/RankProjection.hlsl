// Reproduce the orthographic study *within* a world-space panel. Project
// onto the panel first, then move the vertex toward the centre eye on that
// ray. This preserves the silhouette at off-centre slots and retains actual
// depth ordering and binocular disparity. No extra camera or render texture.
float4 RankClipPosition(float3 vertex, float panelZ)
{
    #if defined(USING_STEREO_MATRICES)
        float3 eyeWS = .5 * (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]);
    #else
        float3 eyeWS = GetCameraPositionWS();
    #endif
    float3 eye = TransformWorldToObject(eyeWS);
    float distanceToPanel = _RankPanelZ - dot(_RankToPanel[2], float4(eye, 1));
    float4 projected = float4(vertex, 1.);
    if (unity_OrthoParams.w <= .5 && distanceToPanel > 0.)
    {
        // All parts are uniformly scaled. Row 2 maps object offsets to panel Z.
        float3 axis = _RankToPanel[2].xyz;
        float depth = _RankPanelZ - panelZ;
        float3 surface = vertex + axis * (depth / dot(axis, axis));
        // Homogeneous weights keep texture interpolation fixed to the surface.
        float relief = max(-.5, depth / distanceToPanel);
        projected = float4(surface + relief * eye, 1. + relief);
    }
    return mul(GetWorldToHClipMatrix(), mul(GetObjectToWorldMatrix(), projected));
}
