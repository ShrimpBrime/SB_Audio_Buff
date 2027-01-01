// SPDX-License-Identifier: GPL-2.0-or-later
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <sddl.h>
#include <array>
#include <cstring>
#include <cwchar>
#include <new>
#include "aeffectx.h"
#include "SampleLimiter.h"

namespace {
constexpr int SlotCount = 16;
struct alignas(8) Slot
{
    volatile LONG taken;
    LONG reserved;
    volatile LONG64 reading;
};
static_assert(sizeof(Slot) == 16, "The desktop reader expects 16-byte slots");

struct Plugin
{
    AEffect effect{};
    SampleLimiter limiter;
    std::array<unsigned char, 17> endpoint{};
    float rate = 48000.0f;
    HANDLE mapping = nullptr;
    Slot* slots = nullptr;
    Slot* slot = nullptr;
    DWORD heldAt = 0;
    DWORD heldReduction = 0;

    void CloseMeter()
    {
        if (slot)
        {
            InterlockedExchange64(&slot->reading, 0);
            InterlockedExchange(&slot->taken, 0);
            slot = nullptr;
        }
        if (slots)
        {
            UnmapViewOfFile(slots);
            slots = nullptr;
        }
        if (mapping)
        {
            CloseHandle(mapping);
            mapping = nullptr;
        }
    }

    void OpenMeter()
    {
        if (std::all_of(endpoint.begin(), endpoint.begin() + 16, [](unsigned char byte) { return byte == 0; }))
            return;
        constexpr wchar_t hex[] = L"0123456789ABCDEF";
        wchar_t name[sizeof(L"Global\\SBABLimiter_v2_") / sizeof(wchar_t) + 32] = L"Global\\SBABLimiter_v2_";
        const size_t offset = std::wcslen(name);
        for (size_t i = 0; i < 16; ++i)
        {
            name[offset + i * 2] = hex[endpoint[i] >> 4];
            name[offset + i * 2 + 1] = hex[endpoint[i] & 15];
        }
        PSECURITY_DESCRIPTOR descriptor = nullptr;
        // The audio host owns writes; desktop users receive read-only meter access.
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(
                L"D:P(A;;GA;;;SY)(A;;GA;;;LS)(A;;GA;;;NS)(A;;GA;;;OW)(A;;GR;;;AU)",
                SDDL_REVISION_1, &descriptor, nullptr))
            return;
        SECURITY_ATTRIBUTES attributes{ sizeof(attributes), descriptor, FALSE };
        mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, &attributes, PAGE_READWRITE, 0, SlotCount * sizeof(Slot), name);
        if (!mapping)
        {
            wchar_t localName[sizeof(name) / sizeof(wchar_t)] = L"Local\\";
            std::wmemcpy(localName + 6, name + 7, std::wcslen(name + 7) + 1);
            mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, &attributes, PAGE_READWRITE, 0, SlotCount * sizeof(Slot), localName);
        }
        LocalFree(descriptor);
        if (!mapping) return;
        slots = static_cast<Slot*>(MapViewOfFile(mapping, FILE_MAP_WRITE, 0, 0, SlotCount * sizeof(Slot)));
        if (!slots) { CloseMeter(); return; }
        for (int index = 0; index < SlotCount; ++index)
        {
            if (InterlockedCompareExchange(&slots[index].taken, 1, 0) == 0)
            {
                slot = &slots[index];
                break;
            }
        }
        if (!slot) CloseMeter();
    }

    void Publish(float minimumGain)
    {
        if (!slot) return;
        float dB = -20.0f * std::log10(std::max(minimumGain, 0.000001f));
        DWORD reduction = static_cast<DWORD>(dB * 1000.0f + 0.5f);
        DWORD now = GetTickCount();
        if (reduction >= heldReduction || now - heldAt >= 160)
        {
            heldAt = now;
            heldReduction = reduction;
        }
        auto value = (static_cast<unsigned long long>(now) << 32) | heldReduction;
        InterlockedExchange64(&slot->reading, static_cast<LONG64>(value));
    }
};

void Process(AEffect* effect, float** input, float** output, int frames)
{
    auto* plugin = static_cast<Plugin*>(effect->ptr3);
    if (frames > 0)
        plugin->Publish(plugin->limiter.Process(input[0], input[1], output[0], output[1], frames));
}

intptr_t Dispatch(AEffect* effect, int opcode, int, intptr_t value, void* pointer, float opt)
{
    auto* plugin = static_cast<Plugin*>(effect->ptr3);
    switch (opcode)
    {
        case effOpen: return 1;
        case effClose:
            plugin->CloseMeter();
            delete plugin;
            return 1;
        case effSetSampleRate:
            plugin->rate = opt;
            return 1;
        case effMainsChanged:
            plugin->CloseMeter();
            if (value)
            {
                plugin->limiter.Reset(plugin->rate, plugin->endpoint[16] == 24);
                plugin->heldReduction = 0;
                plugin->OpenMeter();
            }
            return 1;
        case effSetChunk:
            if (!pointer || value != static_cast<intptr_t>(plugin->endpoint.size())) return 0;
            std::memcpy(plugin->endpoint.data(), pointer, plugin->endpoint.size());
            return 1;
        case effGetChunk:
            if (!pointer) return 0;
            *static_cast<void**>(pointer) = plugin->endpoint.data();
            return static_cast<intptr_t>(plugin->endpoint.size());
        case effGetEffectName:
        case effGetProductString:
            if (!pointer) return 0;
            std::memcpy(pointer, "SBAB Limiter", sizeof("SBAB Limiter"));
            return 1;
        case effGetVendorString:
            if (!pointer) return 0;
            std::memcpy(pointer, "ShrimpBrime", sizeof("ShrimpBrime"));
            return 1;
        case effGetVendorVersion: return 800;
        case effGetVstVersion: return 2400;
        case effGetPlugCategory: return 1;
        default: return 0;
    }
}

void SetParameter(AEffect*, int, float) {}
float GetParameter(AEffect*, int) { return 0.0f; }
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
    effect.unkown_float = 1.0f;
    effect.ptr3 = plugin;
    effect.uniqueID = CCONST('S', 'B', 'L', '7');
    effect.version = 800;
    effect.processReplacing = Process;
    return &effect;
}
