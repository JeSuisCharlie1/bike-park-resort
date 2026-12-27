using BikeParkResort.Gameplay;
using UnityEngine;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// The game draws a new mountain every time it starts. The tests need the same one every
    /// time: this one, whose lake can be seen from where the game's view starts.
    /// </summary>
    static class TestMountain
    {
        public const int Seed = 7;

        public static void MakeOn(Mountain mountain) => mountain.Generate(Seed, MountainSettings.Default);

        /// <summary>
        /// Starts the game on the tests' mountain: the new-game screen is closed, the build
        /// bar is up with nothing in hand, and the view shows the whole resort without waiting
        /// for its glide.
        /// </summary>
        public static void StartGameOn(Mountain mountain)
        {
            MakeOn(mountain);
            Object.FindAnyObjectByType<NewGameScreen>().Begin();
            Object.FindAnyObjectByType<IsoCameraRig>().SnapToStart();
        }
    }
}
