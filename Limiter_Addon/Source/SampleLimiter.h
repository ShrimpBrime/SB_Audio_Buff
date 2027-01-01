// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once

#include <algorithm>
#include <cmath>

class SampleLimiter
{
public:
    static constexpr float Ceiling = 0.891250938f; // -1 dBFS sample peak
    static constexpr float TestCeiling = 0.063095734f; // -24 dBFS diagnostic ceiling

    void Reset(float rate, bool test = false)
    {
        gain = 1.0f;
        ceiling = test ? TestCeiling : Ceiling;
        if (!std::isfinite(rate) || rate < 8000.0f || rate > 384000.0f)
            rate = 48000.0f;
        release = 1.0f - std::exp(-1.0f / (0.100f * rate));
    }

    float Process(const float* left, const float* right, float* outputLeft, float* outputRight, int frames)
    {
        float lowestGain = 1.0f;
        for (int frame = 0; frame < frames; ++frame)
        {
            float l = std::isfinite(left[frame]) ? left[frame] : 0.0f;
            float r = std::isfinite(right[frame]) ? right[frame] : 0.0f;
            float peak = std::max(std::abs(l), std::abs(r));
            gain += (1.0f - gain) * release;
            if (peak > ceiling)
                gain = std::min(gain, ceiling / peak);
            outputLeft[frame] = l * gain;
            outputRight[frame] = r * gain;
            lowestGain = std::min(lowestGain, gain);
        }
        return lowestGain;
    }

private:
    float gain = 1.0f;
    float ceiling = Ceiling;
    float release = 1.0f - std::exp(-1.0f / 4800.0f);
};
