using UnityEngine;
using Unity.Cinemachine;

namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// A fluent builder for creating camera shake effects using Cinemachine Impulse Source.
    /// </summary>
    public class CameraShakeBuilder
    {
        #region Fields & Properties

        private readonly CinemachineImpulseSource m_ImpulseSource;

        private CinemachineImpulseDefinition.ImpulseShapes m_ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
        private CinemachineImpulseDefinition.ImpulseTypes m_ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
        private float m_ImpulseDuration = 0.2f;
        private Vector3 m_Velocity = Vector3.one;
        private Vector3 m_Position = Vector3.zero;
        private bool m_UsePosition = false;

        #endregion

        #region Public Methods

        /// <summary>
        /// Constructor for camera shake builder
        /// </summary>
        public CameraShakeBuilder(CinemachineImpulseSource impulseSource)
        {
            m_ImpulseSource = impulseSource;
        }

        /// <summary>
        /// Sets the duration of the impulse in seconds
        /// </summary>
        public CameraShakeBuilder WithDuration(float duration)
        {
            m_ImpulseDuration = duration;
            return this;
        }

        /// <summary>
        /// Sets the velocity/intensity of the shake
        /// </summary>
        public CameraShakeBuilder WithVelocity(Vector3 velocity)
        {
            m_Velocity = velocity;
            return this;
        }

        /// <summary>
        /// Sets uniform velocity/intensity for all axes
        /// </summary>
        public CameraShakeBuilder WithVelocity(float uniformVelocity)
        {
            m_Velocity = Vector3.one * uniformVelocity;
            return this;
        }

        /// <summary>
        /// Sets the world position where the impulse originates (for distance-based attenuation)
        /// </summary>
        public CameraShakeBuilder AtPosition(Vector3 position)
        {
            m_Position = position;
            m_UsePosition = true;
            return this;
        }

        /// <summary>
        /// Sets the impulse definition parameters (shape, type, and duration) in one call
        /// </summary>
        public CameraShakeBuilder WithImpulseDefinition(CinemachineImpulseDefinition.ImpulseShapes shape, CinemachineImpulseDefinition.ImpulseTypes type, float duration)
        {
            m_ImpulseShape = shape;
            m_ImpulseType = type;
            m_ImpulseDuration = duration;
            return this;
        }

        /// <summary>
        /// Finalizes the configuration and triggers the camera shake impulse
        /// </summary>
        public void Execute()
        {
            // Validate impulse source before attempting to execute
            if (m_ImpulseSource == null)
            {
                Debug.LogError("CameraShakeBuilder: ImpulseSource is null! Cannot execute shake.");
                return;
            }

            // Each shake gets its own definition. Writing to the source's definition would change the
            // scene object at runtime, and Cinemachine reads the definition for the whole shake.
            CinemachineImpulseDefinition definition = CopyDefinition(m_ImpulseSource.ImpulseDefinition);
            definition.ImpulseShape = m_ImpulseShape;
            definition.ImpulseType = m_ImpulseType;
            definition.ImpulseDuration = m_ImpulseDuration;

            // Generate impulse at specific position for distance-based attenuation, or at the source if no position is set
            Vector3 position = m_UsePosition ? m_Position : m_ImpulseSource.transform.position;
            definition.CreateEvent(position, m_Velocity);
        }

        #endregion

        #region Private Methods

        private static CinemachineImpulseDefinition CopyDefinition(CinemachineImpulseDefinition source)
        {
            return new CinemachineImpulseDefinition
            {
                ImpulseChannel = source.ImpulseChannel,
                ImpulseShape = source.ImpulseShape,
                CustomImpulseShape = source.CustomImpulseShape,
                ImpulseDuration = source.ImpulseDuration,
                ImpulseType = source.ImpulseType,
                DissipationRate = source.DissipationRate,
                RawSignal = source.RawSignal,
                AmplitudeGain = source.AmplitudeGain,
                FrequencyGain = source.FrequencyGain,
                RepeatMode = source.RepeatMode,
                Randomize = source.Randomize,
                TimeEnvelope = source.TimeEnvelope,
                ImpactRadius = source.ImpactRadius,
                DirectionMode = source.DirectionMode,
                DissipationMode = source.DissipationMode,
                DissipationDistance = source.DissipationDistance,
                PropagationSpeed = source.PropagationSpeed
            };
        }

        #endregion
    }
}
