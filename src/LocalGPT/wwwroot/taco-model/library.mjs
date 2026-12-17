// Inventory stays in the browser. Size is a display hint only. The worker verifies bytes before use.
export async function readLibrary() {
    const catalog = new Map();
    const imports = new Map();
    async function inspect(directory, visit) {
        if (!directory) return;
        try {
            for await (const [name, handle] of directory.entries()) {
                if (handle.kind !== 'file' || !name.endsWith('.gguf')) continue;
                try {
                    const file = await handle.getFile();
                    if (file.size >= 16) visit(name, file.size);
                } catch { /* The entry may have been removed in another tab. */ }
            }
        } catch { /* An empty or unavailable store must not prevent a manual load. */ }
    }
    try {
        const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('localgpt-taco');
        await inspect(root, name => {
            if (name === 'helper.gguf') imports.set(name, 'Saved Taco model · legacy');
        });
        const child = name => root.getDirectoryHandle(name).catch(() => null);
        await inspect(await child('catalog'), (name, bytes) => catalog.set(name, bytes));
        await inspect(await child('imports'), (key, size) => {
            const match = /^([0-9a-f]{64})--([a-zA-Z0-9._-]{1,96})\.gguf$/.exec(key);
            if (match) imports.set(key, `${match[2]} · ${(size / 1048576).toFixed(1)} MiB · ${match[1].slice(0, 8)}`);
        });
    } catch { /* OPFS can be unavailable in private browsing. */ }
    return { catalog, imports };
}
