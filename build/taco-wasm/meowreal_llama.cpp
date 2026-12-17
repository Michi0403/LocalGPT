#include "llama.h"
#include <cstdint>
#include <string>
#include <vector>
#include <emscripten/emscripten.h>
namespace {
llama_model* model = nullptr;
llama_context* ctx = nullptr;
llama_sampler* sampler = nullptr;
}
extern "C" {
EMSCRIPTEN_KEEPALIVE int meowreal_llama_load(const char* path, int context_size) {
    if (ctx || model) return -1;
    llama_backend_init();
    llama_model_params mp = llama_model_default_params();
    // WorkerFS streams browser File slices. mmap fails with ENODEV on this mount.
    mp.load_mode = LLAMA_LOAD_MODE_NONE;
    // wasm32: llama.cpp's AUTO lazy threshold (4 GiB) truncates to 0 in a 32-bit size_t and would
    // lazy-read every marked tensor. The whole model is loaded into the worker heap instead.
    mp.lazy_mode = LLAMA_LAZY_MODE_OFF;
    model = llama_model_load_from_file(path, mp);
    if (!model) { llama_backend_free(); return -2; }
    llama_context_params cp = llama_context_default_params();
    cp.n_ctx = context_size > 0 ? uint32_t(context_size) : 2048u;
    cp.n_batch = 512;
    ctx = llama_init_from_model(model, cp);
    if (!ctx) { llama_model_free(model); model = nullptr; llama_backend_free(); return -3; }
    sampler = llama_sampler_init_greedy();
    if (!sampler) { llama_free(ctx); ctx = nullptr; llama_model_free(model); model = nullptr; llama_backend_free(); return -4; }
    return 0;
}
EMSCRIPTEN_KEEPALIVE void meowreal_llama_unload() {
    if (sampler) llama_sampler_free(sampler);
    sampler = nullptr;
    if (ctx) llama_free(ctx);
    ctx = nullptr;
    if (model) llama_model_free(model);
    model = nullptr;
    llama_backend_free();
}
EMSCRIPTEN_KEEPALIVE int meowreal_llama_prompt(const char* prompt) {
    if (!model || !ctx || !sampler || !prompt) return -1;
    llama_memory_clear(llama_get_memory(ctx), true);
    llama_sampler_reset(sampler);
    const llama_vocab* vocab = llama_model_get_vocab(model);
    const int needed = -llama_tokenize(vocab, prompt, int32_t(std::char_traits<char>::length(prompt)), nullptr, 0, true, true);
    if (needed <= 0 || needed > int(llama_n_ctx(ctx))) return -2;
    std::vector<llama_token> tokens(static_cast<size_t>(needed), llama_token{});
    int count = llama_tokenize(vocab, prompt, int32_t(std::char_traits<char>::length(prompt)), tokens.data(), needed, true, true);
    if (count < 0) return -3;
    for (int offset = 0; offset < count; offset += 512) {
        const int length = count - offset < 512 ? count - offset : 512;
        llama_batch batch = llama_batch_get_one(tokens.data() + offset, length);
        if (llama_decode(ctx, batch) != 0) return -4;
    }
    return 0;
}
EMSCRIPTEN_KEEPALIVE int meowreal_llama_step(char* out, int capacity) {
    if (!model || !ctx || !sampler || !out || capacity < 2) return -1;
    llama_token token=llama_sampler_sample(sampler,ctx,-1);
    const llama_vocab* vocab=llama_model_get_vocab(model);
    if (llama_vocab_is_eog(vocab,token)) { out[0]=0; return 0; }
    const int bytes=llama_token_to_piece(vocab,token,out,capacity-1,0,true);
    if (bytes < 0 || bytes >= capacity) return -2;
    out[bytes]=0;
    llama_sampler_accept(sampler,token);
    llama_batch batch=llama_batch_get_one(&token,1);
    return llama_decode(ctx,batch)==0 ? bytes : -3;
}
}
