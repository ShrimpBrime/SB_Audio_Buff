// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <vector>

enum class SpaceMode { Off, Echo, Hallway, Amphitheater };

class SpaceProcessor
{
public:
    void Prepare(SpaceMode mode, int amount, float sampleRate)
    {
        enabled = false;
        if (mode == SpaceMode::Off || amount <= 0) return;
        if (!std::isfinite(sampleRate) || sampleRate < 8000 || sampleRate > 384000) sampleRate = 48000;
        const bool echo = mode == SpaceMode::Echo;
        const bool hall = mode == SpaceMode::Hallway;
        constexpr float echoTimes[] = { 250, 500, 750, 1000 };
        constexpr float echoWeights[] = { .55f, .26f, .13f, .06f };
        constexpr float hallTimes[] = { 21, 33, 44, 58, 81, 112 };
        constexpr float amphTimes[] = { 45, 66, 86, 113, 142, 179 };
        constexpr float roomWeights[] = { .26f, .20f, .18f, .15f, .12f, .09f };
        const float* times = echo ? echoTimes : hall ? hallTimes : amphTimes;
        const float* weights = echo ? echoWeights : roomWeights;
        tapCount = echo ? 4 : 6;
        for (int i = 0; i < tapCount; ++i)
        {
            taps[i] = { Samples(times[i], sampleRate), Samples(times[i] + (echo ? 0 : (i % 2 == 0 ? 5 : -3)), sampleRate),
                weights[i], echo ? (i % 2 == 0 ? .15f : .70f) : (i % 2 == 0 ? .30f : .55f) };
        }
        inputLeft.assign(std::max(taps[tapCount - 1].left, taps[tapCount - 1].right) + 1, 0);
        inputRight.assign(inputLeft.size(), 0);
        cursor = 0;
        hasTail = !echo;
        if (hasTail)
        {
            const float combTimes[] = { 29.7f, 37.1f, 41.1f, 47.9f };
            for (std::size_t i = 0; i < combs.size(); ++i)
                combs[i].Prepare(combTimes[i] * (hall ? 1.0f : 1.64f), hall ? .47f : 1.7f,
                    hall ? .24f : .17f, sampleRate);
        }
        // A blend keeps the dry signal immediate. Normalized paths bound peak gain.
        wetMix = std::min(100, amount) * .008f;
        enabled = true;
    }

    void Process(const float* left, const float* right, float* outLeft, float* outRight, int frames) noexcept
    {
        for (int i = 0; i < frames; ++i)
        {
            const float l = left[i];
            const float r = right[i];
            if (!enabled)
            {
                outLeft[i] = l;
                outRight[i] = r;
                continue;
            }

            const float cleanL = Clean(l);
            const float cleanR = Clean(r);
            const std::size_t size = inputLeft.size();
            inputLeft[cursor] = cleanL;
            inputRight[cursor] = cleanR;
            float wetL = 0, wetR = 0;
            for (int tap = 0; tap < tapCount; ++tap)
            {
                const Tap& point = taps[tap];
                const std::size_t atL = (cursor >= point.left ? cursor : cursor + size) - point.left;
                const std::size_t atR = (cursor >= point.right ? cursor : cursor + size) - point.right;
                wetL += point.weight * ((1 - point.cross) * inputLeft[atL] + point.cross * inputRight[atL]);
                wetR += point.weight * ((1 - point.cross) * inputRight[atR] + point.cross * inputLeft[atR]);
            }
            if (++cursor == size) cursor = 0;
            if (hasTail)
            {
                const float a = combs[0].Feed(.80f * cleanL + .20f * cleanR);
                const float b = combs[1].Feed(.80f * cleanR + .20f * cleanL);
                const float c = combs[2].Feed(.65f * cleanL + .35f * cleanR);
                const float d = combs[3].Feed(.65f * cleanR + .35f * cleanL);
                wetL = .55f * wetL + .45f * (.35f * a + .15f * b + .35f * c + .15f * d);
                wetR = .55f * wetR + .45f * (.15f * a + .35f * b + .15f * c + .35f * d);
            }
            outLeft[i] = (1 - wetMix) * cleanL + wetMix * wetL;
            outRight[i] = (1 - wetMix) * cleanR + wetMix * wetR;
        }
    }

private:
    struct Tap { std::size_t left; std::size_t right; float weight; float cross; };

    struct Comb
    {
        std::vector<float> samples;
        std::size_t index = 0;
        float feedback = 0, damping = 0, lowpass = 0;

        void Prepare(float ms, float decay, float damp, float rate)
        {
            samples.assign(Samples(ms, rate), 0);
            feedback = std::pow(.001f, ms / (1000 * decay));
            damping = damp;
            lowpass = 0;
            index = 0;
        }

        float Feed(float input) noexcept
        {
            float previous = samples[index];
            lowpass += damping * (previous - lowpass);
            samples[index] = Clean(input + feedback * lowpass);
            if (++index == samples.size()) index = 0;
            return previous * (1 - feedback);
        }
    };

    static std::size_t Samples(float ms, float rate)
    {
        return static_cast<std::size_t>(ms * rate / 1000 + .5f);
    }

    static float Clean(float value) noexcept
    {
        return std::isfinite(value) && std::abs(value) > 1e-18f ? value : 0;
    }

    std::array<Tap, 6> taps{};
    std::array<Comb, 4> combs{};
    std::vector<float> inputLeft, inputRight;
    std::size_t cursor = 0;
    int tapCount = 0;
    float wetMix = 0;
    bool enabled = false, hasTail = false;
};
