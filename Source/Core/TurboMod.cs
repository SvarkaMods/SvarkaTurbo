using System;
using SvarkaLib.Core;
using SvarkaLib.Settings;
using UnityEngine;
using Verse;

namespace SvarkaTurbo.Core
{
    public class TurboMod : Mod
    {
        public static TurboSettings Settings { get; private set; }

        public TurboMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<TurboSettings>();

            int activeThreads = Settings.GetEffectiveThreadCount();

            SafeLogger.Info(
                $"[SvarkaTurbo v2.2.0] ЦП: {Environment.ProcessorCount} ядер -> " +
                $"выделено рабочих потоков: {activeThreads} " +
                $"(Автовыбор: {Settings.AutoDetectCpuThreads})"
            );
        }

        public override string SettingsCategory() => "SvarkaTurbo (Многопоточность)";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            AutoSettings.DrawSettingsAuto(Settings, inRect);
            base.DoSettingsWindowContents(inRect);
        }
    }
}