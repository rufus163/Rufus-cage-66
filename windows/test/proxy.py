"""A SOCKS5 and HTTP proxy on 127.0.0.1 for the tests; stands in for a VPN app.   proxy.py PORT LOGFILE"""
import asyncio, ipaddress, sys

port, log = int(sys.argv[1]), open(sys.argv[2], "a", buffering=1)


async def pump(reader, writer):
    try:
        while data := await reader.read(65536):
            writer.write(data)
            await writer.drain()
        writer.write_eof()
    except OSError:
        writer.close()


async def client(reader, writer):
    try:
        first = await reader.readexactly(1)
        if first == b"\5":
            await reader.readexactly((await reader.readexactly(1))[0])
            writer.write(b"\5\0")
            _, _, _, kind = await reader.readexactly(4)
            if kind == 3:
                host = (await reader.readexactly((await reader.readexactly(1))[0])).decode()
            else:
                host = str(ipaddress.ip_address(await reader.readexactly(4 if kind == 1 else 16)))
            to, good = int.from_bytes(await reader.readexactly(2), "big"), b"\5\0\0\1\0\0\0\0\0\0"
        else:
            words = (first + await reader.readuntil(b"\r\n\r\n")).split()
            if words[0] != b"CONNECT":
                return writer.close()
            (host, to), good = words[1].decode().rsplit(":", 1), b"HTTP/1.1 200 OK\r\n\r\n"
        log.write(f"{'socks' if first == b'\5' else 'http'} {host}:{to}\n")
        far_reader, far_writer = await asyncio.wait_for(asyncio.open_connection(host, int(to)), 15)
        writer.write(good)
        await asyncio.gather(pump(reader, far_writer), pump(far_reader, writer))
        far_writer.close()
    except (OSError, asyncio.TimeoutError, asyncio.IncompleteReadError, ValueError):
        pass
    writer.close()


async def main():
    async with await asyncio.start_server(client, "127.0.0.1", port) as server:
        await server.serve_forever()

asyncio.run(main())
