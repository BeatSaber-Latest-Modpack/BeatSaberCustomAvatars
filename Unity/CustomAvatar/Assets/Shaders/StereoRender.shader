Shader "Beat Saber Custom Avatars/Stereo Render"
{
	// The reflection is rendered through a frustum fitted to the mirror plane from each eye of the active (HMD) camera,
	// and projected back onto the plane with the same view-projection matrix. The texture therefore stays fixed on the
	// mirror no matter which camera looks at it or where it points (e.g. Camera2 or the smooth camera on the desktop).
	Properties
	{
		_ReflectionTex("Reflection Texture", 2D) = "black" {}
	}

	SubShader
	{
		Tags { "RenderType"="Opaque" }

		Pass
		{
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag

			#include "UnityCG.cginc"

			struct appdata
			{
				float4 vertex : POSITION;

				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f
			{
				float4 vertex : SV_POSITION;
				float3 worldPos : TEXCOORD0;

				UNITY_VERTEX_OUTPUT_STEREO
			};

			sampler2D _ReflectionTex;

			// view-projection matrices the reflection was rendered with, per eye
			float4x4 _ReflectionMatrixLeft;
			float4x4 _ReflectionMatrixRight;

			// 1 when both eyes are side by side in _ReflectionTex
			float _ReflectionStereo;

			v2f vert(appdata v)
			{
				v2f o;

				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_OUTPUT(v2f, o);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

				o.vertex = UnityObjectToClipPos(v.vertex);
				o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

				return o;
			}

			half4 frag(v2f i) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

				#if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED) || defined(UNITY_SINGLE_PASS_STEREO)
				uint eye = unity_StereoEyeIndex;
				#else
				uint eye = 0; // cameras that aren't stereo (desktop cameras) show the left eye's reflection
				#endif

				eye = _ReflectionStereo > 0.5 ? eye : 0;

				float4 clipPos = mul(eye == 1 ? _ReflectionMatrixRight : _ReflectionMatrixLeft, float4(i.worldPos, 1));
				float2 uv = saturate(clipPos.xy / clipPos.w * 0.5 + 0.5);

				if (_ReflectionStereo > 0.5)
				{
					uv.x = uv.x * 0.5 + eye * 0.5;
				}

				return tex2D(_ReflectionTex, uv);
			}
			ENDCG
		}
	}
}
