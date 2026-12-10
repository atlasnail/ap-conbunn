"""Loopback handshake fixture: deliberately rejects authentication before game data is sent."""
import asyncio
import json
from pathlib import Path
import websockets

data = json.loads((Path(__file__).resolve().parents[1] / 'client/Data/world-data.json').read_text(encoding='utf-8'))
game = 'Conbunn Cardboard (Snail Version)'
items = data['unlocks'] + data['abilities'] + ['CD'] + data['fillers'] + data['traps']
names = [row[0] for kind in ('npcs', 'coins', 'cds', 'skins') for row in data[kind]] + ['Visit: ' + area for area in data['regions']]
package = {'cmd': 'DataPackage', 'data': {'games': {game: {
    'item_name_to_id': {name: i for i, name in enumerate(items, 1)},
    'location_name_to_id': {name: i for i, name in enumerate(names, 1)}}}}}


async def client(socket, path):
    sent_data = False
    await socket.send(json.dumps([{'cmd': 'RoomInfo', 'seed_name': 'protocol-regression', 'games': [game]}]))
    async for message in socket:
        for packet in json.loads(message):
            if packet['cmd'] == 'GetDataPackage':
                # Check the socket for an incorrect early Connect while data is deliberately delayed.
                try:
                    early = await asyncio.wait_for(socket.recv(), .15)
                    if any(p['cmd'] == 'Connect' for p in json.loads(early)):
                        await socket.send(json.dumps([{'cmd': 'ConnectionRefused', 'errors': ['AuthenticationBeforeDataPackage']}]))
                        return
                except asyncio.TimeoutError:
                    pass
                await socket.send(json.dumps([package])); sent_data = True
            elif packet['cmd'] == 'Connect':
                if not sent_data:
                    raise RuntimeError('Client authenticated before game data')
                await socket.send(json.dumps([{
                    'cmd': 'Connected', 'team': 0, 'slot': 1, 'players': [],
                    'slot_info': {'1': {'game': game, 'type': 1, 'name': 'Fixture'}},
                    'slot_data': {'content_version': 5, 'cds_required_to_goal': 25},
                    'checked_locations': [], 'missing_locations': list(range(1, len(names) + 1))}]))
            elif packet['cmd'] in ('LocationChecks', 'StatusUpdate'):
                raise RuntimeError('Read-only probe attempted to change progression')


async def main():
    async with websockets.serve(client, '127.0.0.1', 39872):
        print('Protocol fixture listening on 127.0.0.1:39872', flush=True)
        await asyncio.Future()


asyncio.run(main())
