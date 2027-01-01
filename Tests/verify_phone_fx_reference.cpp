// Tests the original native algorithms against the same impulse/limiter cases
// used by the managed sender tests. Does not compile/run the C# port.
#include "../Effects_Addon/Source/SpaceProcessor.h"
#include "../Limiter_Addon/Source/SampleLimiter.h"
#include <cassert>
#include <cmath>
#include <iostream>
#include <vector>

static void close(float got, double expected)
{
    assert(std::abs(got - expected) < 0.000003);
}
int main()
{
    for (int rate : {8000, 44100, 48000, 96000})
    {
        std::vector<float> left(rate * 3, 0), right(rate * 3, 0), l(left.size()), r(left.size());
        left[0] = 1;
        for (SpaceMode mode : {SpaceMode::Echo, SpaceMode::Hallway, SpaceMode::Amphitheater})
        {
            SpaceProcessor p;
            p.Prepare(mode, 100, static_cast<float>(rate));
            p.Process(left.data(), right.data(), l.data(), r.data(), static_cast<int>(l.size()));
            close(l[0], .2); close(r[0], 0);
            if (mode == SpaceMode::Echo)
            {
                close(l[rate / 4], .374); close(r[rate / 4], .066);
                close(l[rate / 2], .0624); close(r[rate / 2], .1456);
            }
            else
            {
                int first = static_cast<int>((mode == SpaceMode::Hallway ? 21.f : 45.f) * rate / 1000 + .5f);
                close(l[first], .8 * .55 * .26 * .7);
                close(r[first], 0);
            }
            double tail = 0;
            for (size_t i=1; i<l.size(); ++i)
            {
                assert(std::isfinite(l[i]) && std::isfinite(r[i]) && std::abs(l[i]) <= 1.001 && std::abs(r[i]) <= 1.001);
                tail += std::abs(l[i]) + std::abs(r[i]);
            }
            assert(tail > .2);
        }
        SampleLimiter limiter;
        limiter.Reset(rate);
        float inputL = 1, inputR = .5f, outputL, outputR;
        float gain = limiter.Process(&inputL, &inputR, &outputL, &outputR, 1);
        close(outputL, SampleLimiter::Ceiling);
        close(outputR, SampleLimiter::Ceiling / 2);
        close(gain, SampleLimiter::Ceiling);
        inputL = .1f; inputR = -.1f;
        for (int i = 0; i < rate/10; ++i) gain = limiter.Process(&inputL, &inputR, &outputL, &outputR, 1);
        assert(gain > SampleLimiter::Ceiling && gain < 1);
        std::cout << rate << " Hz: echo/reflection timing, room tails and linked limiter reference passed\n";
    }
}
