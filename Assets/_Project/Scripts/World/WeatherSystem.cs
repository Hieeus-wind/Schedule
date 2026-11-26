using System;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.World
{
    public enum WeatherType
    {
        Clear = 0,
        Overcast = 1,
        Rain = 2,
        Storm = 3,
        Fog = 4
    }

    [Serializable]
    public class WeatherSaveState
    {
        public WeatherType currentWeather = WeatherType.Clear;
        public WeatherType targetWeather = WeatherType.Clear;
        public bool isEventOverride;
        public float rainIntensity;
        public float stormIntensity;
        public float fogDensity;
        public float puddleWetness;
    }

    /// <summary>
    /// Phase 5.2 Weather & Atmospheric System: Rain, Storm, Fog, Puddles, and daylight intensity linked with WorldClock.
    /// </summary>
    public class WeatherSystem : MonoBehaviour
    {
        public static WeatherSystem Instance { get; private set; }

        [Header("Scene References (Optional - Auto-resolved if null)")]
        public Light sunDirectionalLight;
        public ParticleSystem rainParticles;

        [Header("Weather State")]
        public WeatherType currentWeather = WeatherType.Clear;
        public WeatherType targetWeather = WeatherType.Clear;
        public bool isEventOverride;
        public float transitionSpeed = 0.35f;

        [Header("Atmosphere Outputs")]
        [Range(0f, 1f)] public float rainIntensity;
        [Range(0f, 1f)] public float stormIntensity;
        [Range(0f, 0.08f)] public float fogDensity;
        [Range(0f, 1f)] public float puddleWetness;
        [Range(0f, 1.5f)] public float daylightIntensity = 1f;
        [Range(0.2f, 1f)] public float visibilityMultiplier = 1f;
        public float windSpeed = 2f;

        [Header("Lighting Colors")]
        public Color noonSunColor = new Color(1f, 0.97f, 0.90f);
        public Color sunsetSunColor = new Color(1f, 0.58f, 0.32f);
        public Color nightMoonColor = new Color(0.28f, 0.36f, 0.55f);
        public Color stormFogColor = new Color(0.18f, 0.21f, 0.26f);
        public Color denseFogColor = new Color(0.55f, 0.60f, 0.64f);
        public Color clearFogColor = new Color(0.72f, 0.80f, 0.88f);

        public event Action<WeatherType, WeatherType> OnWeatherChanged;

        private static readonly int PuddleWetnessShaderId = Shader.PropertyToID("_GlobalPuddleWetness");
        private static readonly int RainIntensityShaderId = Shader.PropertyToID("_GlobalRainIntensity");

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            ResolveDirectionalLight();
            ApplyAtmosphereToScene();
        }

        private void Update()
        {
            TickWeather(Time.deltaTime);
        }

        public void SetWeather(WeatherType weather, bool fromWorldEvent = false)
        {
            WeatherType prev = currentWeather;
            targetWeather = weather;
            if (fromWorldEvent)
                isEventOverride = true;

            if (prev != weather)
            {
                currentWeather = weather;
                OnWeatherChanged?.Invoke(prev, weather);
            }
        }

        public void ForceWeatherImmediate(WeatherType weather, bool fromWorldEvent = false)
        {
            SetWeather(weather, fromWorldEvent);
            GetTargetMetrics(weather, out rainIntensity, out stormIntensity, out fogDensity, out windSpeed, out visibilityMultiplier);
            if (weather == WeatherType.Rain || weather == WeatherType.Storm)
                puddleWetness = Mathf.Max(puddleWetness, weather == WeatherType.Storm ? 0.9f : 0.6f);
            else if (weather == WeatherType.Clear)
                puddleWetness = 0f;

            UpdateDaylightFromClock();
            ApplyAtmosphereToScene();
        }

        public void ClearWeatherOverride()
        {
            isEventOverride = false;
            SetWeather(WeatherType.Clear, fromWorldEvent: false);
        }

        public void TickWeather(float deltaSeconds)
        {
            if (deltaSeconds <= 0f) return;

            GetTargetMetrics(targetWeather, out float targetRain, out float targetStorm, out float targetFog, out float targetWind, out float targetVis);
            float step = Mathf.Clamp01(deltaSeconds * Mathf.Max(0.05f, transitionSpeed));

            rainIntensity = Mathf.MoveTowards(rainIntensity, targetRain, step);
            stormIntensity = Mathf.MoveTowards(stormIntensity, targetStorm, step);
            fogDensity = Mathf.MoveTowards(fogDensity, targetFog, step * 0.05f);
            windSpeed = Mathf.MoveTowards(windSpeed, targetWind, step * 10f);
            visibilityMultiplier = Mathf.MoveTowards(visibilityMultiplier, targetVis, step);

            // Puddles accumulate during rain/storm and evaporate slowly when dry
            if (rainIntensity > 0.1f)
            {
                puddleWetness = Mathf.Clamp01(puddleWetness + (rainIntensity * 0.08f * deltaSeconds));
            }
            else
            {
                puddleWetness = Mathf.Clamp01(puddleWetness - (0.03f * deltaSeconds));
            }

            UpdateDaylightFromClock();
            ApplyAtmosphereToScene();
        }

        public void UpdateDaylightFromClock()
        {
            float hour = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 12f;

            // Smooth daylight curve: sunrise 6:00, solar noon 13:00, sunset 20:00
            float rawSun;
            if (hour >= 6f && hour <= 20f)
            {
                float normalized = (hour - 6f) / 14f; // 0..1
                rawSun = Mathf.Sin(normalized * Mathf.PI); // 0 -> 1 -> 0
            }
            else
            {
                rawSun = 0f;
            }

            float weatherAttenuation;
            switch (currentWeather)
            {
                case WeatherType.Overcast: weatherAttenuation = 0.72f; break;
                case WeatherType.Rain: weatherAttenuation = 0.55f; break;
                case WeatherType.Storm: weatherAttenuation = 0.32f; break;
                case WeatherType.Fog: weatherAttenuation = 0.65f; break;
                default: weatherAttenuation = 1.0f; break;
            }

            // Night moonlight floor = 0.12
            daylightIntensity = Mathf.Max(0.12f, rawSun * weatherAttenuation);

            if (sunDirectionalLight != null)
            {
                float pitch = (hour >= 6f && hour <= 20f)
                    ? Mathf.Lerp(10f, 170f, (hour - 6f) / 14f)
                    : -30f;
                sunDirectionalLight.transform.rotation = Quaternion.Euler(pitch, 35f, 0f);
                sunDirectionalLight.intensity = daylightIntensity * 1.25f;

                if (rawSun <= 0.02f)
                    sunDirectionalLight.color = nightMoonColor;
                else if (rawSun < 0.35f)
                    sunDirectionalLight.color = Color.Lerp(sunsetSunColor, noonSunColor, rawSun / 0.35f);
                else
                    sunDirectionalLight.color = noonSunColor;
            }
        }

        public WeatherSaveState ExportSaveData()
        {
            return new WeatherSaveState
            {
                currentWeather = currentWeather,
                targetWeather = targetWeather,
                isEventOverride = isEventOverride,
                rainIntensity = rainIntensity,
                stormIntensity = stormIntensity,
                fogDensity = fogDensity,
                puddleWetness = puddleWetness
            };
        }

        public void ImportSaveData(WeatherSaveState state)
        {
            if (state == null) return;
            currentWeather = state.currentWeather;
            targetWeather = state.targetWeather;
            isEventOverride = state.isEventOverride;
            rainIntensity = Mathf.Clamp01(state.rainIntensity);
            stormIntensity = Mathf.Clamp01(state.stormIntensity);
            fogDensity = Mathf.Clamp(state.fogDensity, 0f, 0.08f);
            puddleWetness = Mathf.Clamp01(state.puddleWetness);
            UpdateDaylightFromClock();
            ApplyAtmosphereToScene();
        }

        private void ApplyAtmosphereToScene()
        {
            RenderSettings.fog = fogDensity > 0.0005f;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.ambientIntensity = Mathf.Lerp(0.35f, 1.0f, daylightIntensity);

            if (currentWeather == WeatherType.Storm)
                RenderSettings.fogColor = stormFogColor;
            else if (currentWeather == WeatherType.Fog)
                RenderSettings.fogColor = denseFogColor;
            else
                RenderSettings.fogColor = clearFogColor;

            Shader.SetGlobalFloat(PuddleWetnessShaderId, puddleWetness);
            Shader.SetGlobalFloat(RainIntensityShaderId, rainIntensity);

            if (rainParticles != null)
            {
                var emission = rainParticles.emission;
                emission.rateOverTime = rainIntensity * 450f + stormIntensity * 350f;
                if (rainIntensity > 0.05f && !rainParticles.isPlaying)
                    rainParticles.Play();
                else if (rainIntensity <= 0.05f && rainParticles.isPlaying)
                    rainParticles.Stop();
            }
        }

        private void ResolveDirectionalLight()
        {
            if (sunDirectionalLight != null) return;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    sunDirectionalLight = lights[i];
                    return;
                }
            }
        }

        private static void GetTargetMetrics(
            WeatherType weather,
            out float rain,
            out float storm,
            out float fog,
            out float wind,
            out float visibility)
        {
            switch (weather)
            {
                case WeatherType.Overcast:
                    rain = 0f; storm = 0f; fog = 0.004f; wind = 5f; visibility = 0.88f;
                    break;
                case WeatherType.Rain:
                    rain = 0.75f; storm = 0f; fog = 0.012f; wind = 11f; visibility = 0.70f;
                    break;
                case WeatherType.Storm:
                    rain = 1.0f; storm = 1.0f; fog = 0.024f; wind = 24f; visibility = 0.45f;
                    break;
                case WeatherType.Fog:
                    rain = 0f; storm = 0f; fog = 0.045f; wind = 3f; visibility = 0.35f;
                    break;
                default:
                    rain = 0f; storm = 0f; fog = 0.001f; wind = 2f; visibility = 1.0f;
                    break;
            }
        }
    }
}
