"""Private BW lab input through the same PilotRoam commands as DsRoamStates.cs."""
import mmap
import secrets
import struct
import time

from PIL import Image
from nds_bw_route import LAB, require


class MuseumSteps:
    TAG = 8209*8 + 256*192*8

    def __init__(self, game):
        self.game = game
        folder=game.directory.resolve()
        roam=(folder.parent==LAB.resolve()/'black-roam' and folder.name.startswith(('IRA','IRB'))
              and folder.name.startswith(game.code+'-') and (folder/'expected.plan').is_file())
        require(roam or folder.parent == LAB.resolve() and
                game.directory.name.startswith(('bw2-museum-','bw2-overlook-','bw2-road-','bw2-office-','bw2-fungus-','bw2-bridge-','bw2-castelia-')),
                "Expected an isolated NDS test fixture")
        self.check()
        self.owner = secrets.randbelow(0xffffff) + 1
        self.stamp = None
        self.view = mmap.mmap(-1, self.TAG+40+256*192*4, tagname=f'PokeRNGPilot.NDS.{game.game_pid}',
                              access=mmap.ACCESS_WRITE)

    def check(self):
        require(self.game.owns(self.game.window) and not self.game.user.IsWindowVisible(self.game.window),
                'Lost private hidden emulator')

    def read(self, off):
        return struct.unpack_from('<Q',self.view,self.TAG+off)[0]

    def send(self, op, args=0, retries=2):
        self.check()
        require(self.read(0) == 0x524F4131 and self.read(8) == 0 and
                self.read(32)>>8 == (0 if op==1 else self.owner), 'Unexpected lab owner')
        stamp = int(time.time()*1000) & 0xffffffff
        while stamp == self.stamp:
            time.sleep(.001)
            stamp = int(time.time()*1000) & 0xffffffff
        self.stamp = stamp
        token = (stamp<<32) | (self.owner<<8)
        self.view[self.TAG+16:self.TAG+24] = struct.pack('<Q',args)
        self.view[self.TAG+8:self.TAG+16] = struct.pack('<Q',token|op)
        end = time.monotonic()+8+(args>>32)*.05
        while time.monotonic()<end:
            reply = self.read(24)
            if reply & ~255 == token:
                # melonDS rejects Stale before executing the operation.
                # Never replay a timeout, an ownership failure or a real step.
                if reply & 255 == 7 and retries:
                    time.sleep(.02)
                    return self.send(op, args, retries-1)
                require(reply == token, f'Museum command {op} failed: {reply & 255}')
                return
            time.sleep(.005)
        raise TimeoutError(f'Museum command {op}')

    def __enter__(self):
        self.send(1)
        self.send(2)
        return self

    def __exit__(self, exc, *_):
        try:
            self.send(11 if exc else 10,0 if exc or getattr(self,'stay_paused',False) else 1)
        finally:
            self.view.close()

    def step(self, frames, mask=0):
        require(1 <= frames <= 1200 and 0 <= mask <= 4095,'Bad museum input')
        self.send(8, (frames<<32) | mask)

    def tap(self, mask, frames):
        self.step(3,mask)
        self.step(frames-3)

    def shot(self):
        self.send(9)
        return Image.frombytes('RGB',(256,192),self.view[self.TAG+40:], 'raw', 'BGRX')

    def target(self):
        d = self.game.directory
        boot = (d/'test-profile/boot.txt').read_text('utf-8-sig').splitlines()[-1].split()
        require(boot[0] == self.game.code and boot[3] == (d/'expected.seed').read_text(),
                'Wrong launch selection')
        seed = int(boot[3],16)
        self.lookup = {}
        for frame in range(max(512,int(boot[4])+256)):
            self.lookup[seed] = frame
            seed = (seed * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
        return int(boot[4])

    def pid_frame(self):
        # Read only after a Step acknowledgement, when simulation is paused.
        with (self.game.directory/'frames.tsv').open("rb") as stream:
            size=stream.seek(0,2)
            stream.seek(max(0,size-128))
            line=stream.read().splitlines()[-1]
        state = int(line.split()[1],16)
        require(state in self.lookup,'Unknown PID stream')
        return self.lookup[state]

    def enter_museum(self):
        from nds_bw2_museum import STREET, MUSEUM, X, Y
        from nds_bw2_sword_entry import player
        # Loading a save from another season may show several successive
        # season cards. An Up sent during one of them is ignored. Only retry
        # outside, never walk an extra tile after the warp starts.
        marker = self.game.directory/'position-probe'
        marker.touch(exist_ok=False)
        try:
            for attempt in range(6):
                for _ in range(80):
                    image = self.shot()
                    colors = image.convert('L').histogram()
                    if sum(colors[60:220]) > 8000 and sum(colors[120:]) > 3000:
                        break
                    self.step(12)
                else:
                    raise TimeoutError('Museum entrance still obscured')
                position = self.game.snapshot(7)
                zone = position['map']
                tile = player(position, self.game.code)
                if zone == MUSEUM:
                    require(tile == (0,12,0,28), f'Unexpected museum entrance: {tile}')
                    return
                # B2 starts facing south, W2 north. The first Up can
                # turn the player in place, so verify the tile before retry.
                require(zone == STREET and tile[1:] == (X,0,Y),
                        f'Unexpected position before museum: {zone} {tile}')
                self.tap(64,260)
            raise TimeoutError('Could not enter museum')
        finally:
            marker.unlink()

    def approach(self, planned):
        # Close C-Gear confirmation, wait for winter, then cross the museum door.
        # The wall clock does not tell us when the map is accepting input.
        goal = self.target() if planned else None
        self.tap(1,550)
        if self.game.code[2] in 'DE':
            self.enter_museum()
        else:
            self.tap(64,260)
        for mask in (64,64,64,16,16,16):
            self.tap(mask,40)
        if not planned:
            self.tap(1,65)
            return
        self.advance_to_dialogue(goal, 'counter')

    def advance_to_dialogue(self, goal, site):
        before = self.pid_frame()
        require(before <= goal, f'Passed target before {site}: {before}/{goal}')
        # A fixed number of ticks after loading can give a different NPC
        # sequence. Observe the live stream and never press A after a skip.
        frame, wait=before,0
        while frame<goal and wait<900:
            step=1 if goal-frame<=2 else 4
            self.step(step)
            wait+=step
            frame=self.pid_frame()
        require(frame==goal, f'{site} missed {goal} at {frame} after {wait} ticks')
        if site=="overlook":
            # The field fades in before input is enabled. Stop tapping as
            # soon as the top speech bubble appears, before choosing a ball.
            for _ in range(60):
                require(self.pid_frame()==goal,'Overlook advanced before dialogue')
                self.tap(1,7)
                text=self.shot().crop((12,24,234,41)).convert('L')
                if sum(text.histogram()[240:])>2900:
                    break
            else:
                raise TimeoutError("Bianca's dialogue did not appear")
        else:
            self.tap(1,65)
        observed=self.pid_frame()
        print(self.game.code,site,before,'wait',wait,'target',goal,'after A',observed,flush=True)
        require(observed==goal,'NPC advanced before conversation')
        return wait
