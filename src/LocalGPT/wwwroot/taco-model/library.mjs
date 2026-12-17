// Inventory stays in the browser. Size is a display hint only. The worker verifies bytes before use.
export async function readLibrary() {
    const catalog = new Map();
    const imports = new Map();
    let available = true;
    async function child(directory, name) {
        try { return await directory.getDirectoryHandle(name); }
        catch (error) {
            if (error.name !== 'NotFoundError') available = false;
            return null;
        }
    }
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
        } catch { available = false; }
    }
    try {
        const root = await child(await navigator.storage.getDirectory(), 'localgpt-taco');
        if (!root) return { catalog, imports, available };
        await inspect(root, name => {
            if (name === 'helper.gguf') imports.set(name, 'Saved Taco model · legacy');
        });
        await inspect(await child(root, 'catalog'), (name, bytes) => catalog.set(name, bytes));
        await inspect(await child(root, 'imports'), (key, size) => {
            const match = /^([0-9a-f]{64})--([a-zA-Z0-9._-]{1,96})\.gguf$/.exec(key);
            if (match) imports.set(key, `${match[2]} · ${(size / 1048576).toFixed(1)} MiB · ${match[1].slice(0, 8)}`);
        });
    } catch { available = false; }
    return { catalog, imports, available };
}
