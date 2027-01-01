#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <vector>
#include <cassert>
#include <iostream>
#include <random>
#include "../Effects_Addon/Source/SpaceProcessor.h"
namespace legacy {
#include "../Effects_Addon/Legacy_Source/SpaceProcessor.h"
}
int main() {
    for(int rate : {8000,44100,48000,96000,192000,384000}) for(int mode=0;mode<4;++mode) for(int amount:{0,25,100}) {
        SpaceProcessor current;
        legacy::SpaceProcessor previous;
        current.Prepare(static_cast<SpaceMode>(mode),amount,rate);
        previous.Prepare(static_cast<legacy::SpaceMode>(mode),amount,rate);
        std::mt19937 rg(23);
        std::uniform_real_distribution<float> d(-1,1);
        for (int i=0;i<rate*2;++i) {
            float l=d(rg),r=d(rg),a,b,c,e;
            current.Process(&l,&r,&a,&b,1);
            previous.Process(&l,&r,&c,&e,1);
            assert(a==c && b==e);
        }
    }
    std::cout << "PASS: all original effect modes including Off are sample-identical at 6 rates and 3 amounts.\n";
}
