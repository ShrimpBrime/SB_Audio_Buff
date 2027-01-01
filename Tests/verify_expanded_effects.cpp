// Exercise the actual expanded VST entry point and native DSP without a Windows host.
#ifndef _WIN32
#define __declspec(x)
#endif
#include "../Effects_Addon/Source/Plugin.cpp"
#include <cassert>
#include <iostream>
#include <limits>
#include <random>
#include <vector>

static intptr_t Host(AEffect*, int opcode, int, intptr_t, void*, float)
{
    return opcode == audioMasterVersion ? 2400 : 0;
}

static void close(float actual, float expected, float tolerance = 0.000005f)
{
    assert(std::isfinite(actual));
    assert(std::abs(actual - expected) <= tolerance);
}

static void checkImpulse(int rate, SpaceMode mode, float firstMs, float mix)
{
    auto* plugin = VSTPluginMain(Host);
    assert(plugin && plugin->magic == kEffectMagic && plugin->numInputs == 2 && plugin->numOutputs == 2);
    auto call = [&](int op, intptr_t value = 0, void* data = nullptr, float opt = 0) {
        return plugin->dispatcher(plugin, op, 0, value, data, opt);
    };
    assert(call(effOpen) == 1 && call(effGetVendorVersion) == 919);
    assert(call(effSetSampleRate, 0, nullptr, static_cast<float>(rate)) == 1);
    unsigned char bad[] = {8, 100}, badAmount[] = {4, 101};
    assert(call(effSetChunk, 2, bad) == 0 && call(effSetChunk, 2, badAmount) == 0);
    unsigned char chunk[] = {static_cast<unsigned char>(mode), 100};
    assert(call(effSetChunk, 2, chunk) == 1);
    void* data = nullptr;
    assert(call(effGetChunk, 0, &data) == 2 && std::memcmp(data, chunk, 2) == 0);
    assert(call(effMainsChanged, 1) == 1);

    const int n = rate * 5;
    std::vector<float> l(n, 0), r(n, 0), outL(n), outR(n);
    l[0] = 1;
    float* input[] = {l.data(), r.data()}, *output[] = {outL.data(), outR.data()};
    // Process through the actual VST callback, including multiple block sizes.
    for (int i = 0; i < n; i += 239)
    {
        input[0] = &l[i]; input[1] = &r[i];
        output[0] = &outL[i]; output[1] = &outR[i];
        plugin->processReplacing(plugin, input, output, std::min(239, n - i));
    }

    if (mode == SpaceMode::StereoWidth)
    {
        close(outL[0], .75f); close(outR[0], -.25f);
        for (int i = 1; i < n; ++i) { close(outL[i], 0); close(outR[i], 0); }
    }
    else
    {
        close(outL[0], 1 - mix); close(outR[0], 0);
        const int first = static_cast<int>(firstMs * rate / 1000 + .5f);
        for (int i = 1; i < first; ++i) { close(outL[i], 0); close(outR[i], 0); }
        close(outL[first], mix * .55f * .26f * .7f);
        close(outR[first], 0);
        double early = 0, late = 0;
        for (int i = 1; i < n; ++i)
        {
            assert(std::isfinite(outL[i]) && std::isfinite(outR[i]));
            double v = std::abs(outL[i]) + std::abs(outR[i]);
            if (i < rate / 2) early += v; else late += v;
            assert(std::abs(outL[i]) <= 1.00001f && std::abs(outR[i]) <= 1.00001f);
        }
        assert(early > .10);
        if (mode == SpaceMode::StudioRoom) assert(late < .001);
        else if (mode == SpaceMode::Cathedral) assert(late > .01);
        std::cout << "mode " << static_cast<int>(mode) << ", " << rate << " Hz: late absolute tail " << late << "\n";
    }

    call(effMainsChanged, 0);
    call(effClose);
}

int main()
{
    for (int rate : {8000, 44100, 48000, 96000, 192000, 384000})
    {
        checkImpulse(rate, SpaceMode::ConcertHall, 32, .8f);
        checkImpulse(rate, SpaceMode::StudioRoom, 6, .4f);
        checkImpulse(rate, SpaceMode::Cathedral, 61, .8f);
        checkImpulse(rate, SpaceMode::StereoWidth, 0, .8f);

        // Check width at intermediate and zero amounts and mono/anti-phase preservation.
        float left[] = {.5f, .8f, 1}, right[] = {.5f, -.8f, 0}, l[3], r[3];
        SpaceProcessor width;
        for (int amount : {0, 25, 100})
        {
            width.Prepare(SpaceMode::StereoWidth, amount, static_cast<float>(rate));
            width.Process(left, right, l, r, 3);
            float midScale = 1 - .005f * amount;
            close(l[0], .5f * midScale); close(r[0], .5f * midScale);
            close(l[1], .8f); close(r[1], -.8f);
            close(l[2], .5f * (midScale + 1)); close(r[2], .5f * (midScale - 1));
        }

        // Full-scale independent stereo, arbitrary block boundaries, each mode.
        std::mt19937 random(1123);
        std::uniform_real_distribution<float> sample(-1.f, 1.f);
        for (int mode = 0; mode <= 7; ++mode)
        {
            SpaceProcessor p;
            p.Prepare(static_cast<SpaceMode>(mode), 100, static_cast<float>(rate));
            for (int i = 0; i < rate; ++i)
            {
                float x = sample(random), y = sample(random), a, b;
                p.Process(&x, &y, &a, &b, 1);
                assert(std::isfinite(a) && std::isfinite(b) && std::abs(a) <= 1.00001f && std::abs(b) <= 1.00001f);
            }
        }
    }
    std::cout << "PASS: expanded VST chunk validation and callbacks, 6 sample rates, distinct reflection/tail timing, bounded samples and exact width math.\n";
}
