/*The MIT License (MIT)

Copyright (c) 2021-Present, Wencong Yang (yangwc3@mail2.sysu.edu.cn).

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.*/

#include "WindowsApp.h"

#include <iostream>

int main(int, char**) {
    WindowsApp app;
    if (SDL_Init(SDL_INIT_VIDEO) != 0) {
        std::cerr << SDL_GetError() << '\n';
        return 1;
    }
    SDL_Window* window = SDL_CreateWindow(app.title(), SDL_WINDOWPOS_CENTERED,
        SDL_WINDOWPOS_CENTERED, app.width, app.height, SDL_WINDOW_SHOWN);
    SDL_Renderer* renderer = window ? SDL_CreateRenderer(window, -1, 0) : nullptr;
    if (!renderer) {
        std::cerr << SDL_GetError() << '\n';
        if (window) SDL_DestroyWindow(window);
        SDL_Quit();
        return 1;
    }

    std::cout << "Left click: add point | 1/2: Bernstein/de Casteljau | G: draw | "
                 "A: toggle AA | C: clear | Esc: exit\n";
    bool running = true;
    while (running) {
        app.draw(renderer);
        SDL_RenderPresent(renderer);
        // While idle the canvas only changes in response to a window or input event.
        SDL_Event event;
        if (app.generating()) SDL_Delay(16);
        int pending = app.generating() ? SDL_PollEvent(&event) : SDL_WaitEvent(&event);
        while (pending) {
            if (!app.processEvent(event)) {
                running = false;
                break;
            }
            if (event.type == SDL_KEYDOWN) SDL_SetWindowTitle(window, app.title());
            pending = SDL_PollEvent(&event);
        }
        app.advance(5);
    }

    SDL_DestroyRenderer(renderer);
    SDL_DestroyWindow(window);
    SDL_Quit();
    return 0;
}
