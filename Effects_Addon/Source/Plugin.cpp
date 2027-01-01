// SPDX-License-Identifier: GPL-2.0-or-later
#if defined(_WIN32) && !defined(_WIN64)
#error Build the SBAB effects add-on for Windows x64.
#endif
#include <array>
#include <cstdint>
#include <cstring>
#include <new>
#include "aeffectx.h"
#include "SpaceProcessor.h"

namespace {
struct Plugin
{
    AEffect effect{};
    SpaceProcessor dsp;
    std::array<unsigned char, 2> settings{};
    float rate = 48000;
};

void Process(AEffect* effect, float** input, float** output, int frames)
{
    auto* plugin = static_cast<Plugin*>(effect->ptr3);
    plugin->dsp.Process(input[0], input[1], output[0], output[1], frames);
}

intptr_t Dispatch(AEffect* effect, int opcode, int, intptr_t value, void* pointer, float opt)
{
    auto* plugin = static_cast<Plugin*>(effect->ptr3);
    switch (opcode)
    {
        case effOpen: return 1;
        case effClose:
            delete plugin;
            return 1;
        case effSetSampleRate:
            plugin->rate = opt;
            return 1;
        case effMainsChanged:
            if (value)
            {
                try { plugin->dsp.Prepare(static_cast<SpaceMode>(plugin->settings[0]), plugin->settings[1], plugin->rate); }
                catch (const std::bad_alloc&) { return 0; }
            }
            return 1;
        case effSetChunk:
            if (!pointer || value != static_cast<intptr_t>(plugin->settings.size())) return 0;
            {
                const auto* bytes = static_cast<const unsigned char*>(pointer);
                if (bytes[0] > static_cast<unsigned char>(SpaceMode::StereoWidth) || bytes[1] > 100) return 0;
                std::memcpy(plugin->settings.data(), bytes, plugin->settings.size());
            }
            return 1;
        case effGetChunk:
            if (!pointer) return 0;
            *static_cast<void**>(pointer) = plugin->settings.data();
            return static_cast<intptr_t>(plugin->settings.size());
        case effGetEffectName:
        case effGetProductString:
            if (!pointer) return 0;
            std::memcpy(pointer, "SBAB Effects", sizeof("SBAB Effects"));
            return 1;
        case effGetVendorString:
            if (!pointer) return 0;
            std::memcpy(pointer, "ShrimpBrime", sizeof("ShrimpBrime"));
            return 1;
        case effGetVendorVersion: return 919;
        case effGetVstVersion: return 2400;
        case effGetPlugCategory: return 1;
        default: return 0;
    }
}

void SetParameter(AEffect*, int, float) {}
float GetParameter(AEffect*, int) { return 0; }
}

extern "C" __declspec(dllexport) AEffect* VSTPluginMain(audioMasterCallback host)
{
    if (!host || !host(nullptr, audioMasterVersion, 0, 0, nullptr, 0.0f)) return nullptr;
    auto* plugin = new (std::nothrow) Plugin;
    if (!plugin) return nullptr;
    AEffect& effect = plugin->effect;
    effect.magic = kEffectMagic;
    effect.dispatcher = Dispatch;
    effect.process = Process;
    effect.setParameter = SetParameter;
    effect.getParameter = GetParameter;
    effect.numPrograms = 1;
    effect.numInputs = 2;
    effect.numOutputs = 2;
    effect.flags = effFlagsCanReplacing | effFlagsProgramChunks;
    effect.unkown_float = 1;
    effect.ptr3 = plugin;
    effect.uniqueID = CCONST('S', 'B', 'E', '9');
    effect.version = 919;
    effect.processReplacing = Process;
    return &effect;
}
