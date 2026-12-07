using System;
using UnityEngine;

namespace AllInSect
{
    public sealed class MoscowWallClock : MonoBehaviour
    {
        private static readonly TimeSpan MoscowOffset = TimeSpan.FromHours(3);

        [SerializeField] private Transform hourHand;
        [SerializeField] private Transform minuteHand;
        [SerializeField] private Transform secondHand;

        private long displayedSecond = -1;

        private void Update()
        {
            var now = DateTimeOffset.UtcNow;
            long second = now.ToUnixTimeSeconds();
            if (displayedSecond == second) return;
            displayedSecond = second;
            SetTime(now);
        }

        private void SetTime(DateTimeOffset utc)
        {
            var moscow = utc.ToOffset(MoscowOffset);
            float minutes = moscow.Minute + moscow.Second / 60f;
            hourHand.localRotation = Clockwise((moscow.Hour % 12 + minutes / 60f) * 30f);
            minuteHand.localRotation = Clockwise(minutes * 6f);
            secondHand.localRotation = Clockwise(moscow.Second * 6f);
        }

        private static Quaternion Clockwise(float degrees) => Quaternion.AngleAxis(-degrees, Vector3.forward);
    }
}
