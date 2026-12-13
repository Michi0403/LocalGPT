"""Optional transport integration fixture. Requires AsyncSSH 2.24.2 and a built OneWireInteraction."""
import asyncio
import os
from pathlib import Path
import tempfile

import asyncssh


async def run(root):
    client = asyncssh.generate_private_key('ssh-ed25519')
    identity = asyncssh.generate_private_key('ssh-ed25519')
    key_path = root / 'fixture.key'
    key_path.touch(mode=0o600)
    client.write_private_key(key_path)
    (root / 'pin').write_text(identity.get_fingerprint('sha256'))
    remote = root / 'remote'
    stage = remote / 'stage'
    stage.mkdir(parents=True)
    (remote / 'linked').symlink_to('stage', target_is_directory=True)
    (stage / 'linked.zip').symlink_to('sample.zip')
    commands = []

    class Server(asyncssh.SSHServer):
        def public_key_auth_supported(self):
            return True

        def validate_public_key(self, username, key):
            return username == 'fixture' and key == client.convert_to_public()

    async def command(process):
        # Record the fixed test command. No command interpreter is involved.
        commands.append(process.command)
        process.exit(0)

    async with asyncssh.listen('127.0.0.1', 0, server_factory=Server, server_host_keys=[identity],
                               process_factory=command, sftp_factory=lambda channel: asyncssh.SFTPServer(
                                   channel, chroot=os.fsencode(remote))) as server:
        (root / 'port').write_text(str(server.get_port()))
        env = os.environ.copy()
        for name in ('CFFIXED_USER_HOME', 'HOME', 'APPDATA', 'LOCALAPPDATA', 'USERPROFILE', 'XDG_DATA_HOME'):
            env[name] = str(root)
        env.update(LocalGptDatabase__Path=str(root / 'qa.db'), DOTNET_USE_POLLING_FILE_WATCHER='1',
                   DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE='false')
        dll = Path(__file__).parent / 'bin/Release/net10.0/OneWireInteraction.dll'
        process = await asyncio.create_subprocess_exec('dotnet', str(dll), '--ssh-loopback', str(root), env=env)
        try:
            code = await asyncio.wait_for(process.wait(), 90)
        finally:
            if process.returncode is None:
                process.kill()
                await process.wait()
        if code or commands != ['(/usr/bin/systemctl is-active --quiet nginx) </dev/null >/dev/null 2>&1']:
            raise RuntimeError('The fixture expected exactly one command on the pinned connection.')
        if {path.name for path in stage.iterdir()} != {'sample.zip', 'linked.zip'}:
            raise RuntimeError('Remote partial file left behind.')


if __name__ == '__main__':
    validation = Path.cwd() / 'artifacts' / 'validation'
    validation.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='localgpt-ssh-', dir=validation) as workspace:
        asyncio.run(run(Path(workspace).resolve()))
