import os
import socket
import threading
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

import ctr_lab_guard as guard


class LabGuardTest(unittest.TestCase):
    def test_main_program_and_other_emulators_are_ignored(self):
        entries = enumerate(['PokeRNGPilot.exe', 'melonDS.exe', 'mGBA.exe', 'Azahar.exe'], 39)
        def advance(handle, ptr):
            pid, name = next(entries, (0, None))
            if name is None:
                guard.c.set_last_error(18)
                return False
            ptr._obj.name = name
            ptr._obj.pid = pid
            return True
        with patch.object(guard.k, 'CreateToolhelp32Snapshot', return_value=1), \
             patch.object(guard.k, 'CloseHandle'), \
             patch.object(guard.k, 'Process32FirstW', side_effect=advance), \
             patch.object(guard.k, 'Process32NextW', side_effect=advance):
            self.assertEqual(guard.sessions(), {42: 'azahar.exe'})

    def test_another_azahar_arrives_after_launch(self):
        self.check_yield({42: 'azahar.exe', 43: 'azahar.exe'}, [42])

    def test_other_port_owner_after_launch(self):
        self.check_yield({42: 'azahar.exe'}, [43])

    def check_yield(self, active, owners):
        stopped = threading.Event()
        lab = Mock(pid=42)
        lab.poll.return_value = None
        lab.terminate.side_effect = stopped.set
        with patch.object(guard, 'sessions', side_effect=[
                {}, active]), \
             patch.object(guard, 'rpc_owners', side_effect=[[], owners]), \
             patch.object(guard.subprocess, 'Popen', return_value=lab):
            self.assertIs(guard.launch('work/ctr-scenes', 'unused', {}), lab)
            self.assertTrue(stopped.wait(2))
            lab.terminate.assert_called_once_with()

    def test_occupied_port_prevents_launch(self):
        with patch.object(guard, 'sessions', return_value={}), \
             patch.object(guard, 'rpc_owners', return_value=[42]), \
             patch.object(guard.subprocess, 'Popen') as start:
            with self.assertRaisesRegex(RuntimeError, 'port occupied'):
                guard.launch('work/ctr-scenes', 'unused', {})
            start.assert_not_called()
            with self.assertRaisesRegex(RuntimeError, 'exclusive'):
                guard.require_lab('work/ctr-scenes')

    def test_local_udp_owner(self):
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
            sock.bind(('127.0.0.1', 0))
            self.assertEqual(guard.rpc_owners(sock.getsockname()[1]), [os.getpid()])

    def test_recheck_every_send(self):
        original = Mock()
        client = SimpleNamespace(port=45987, socket=original)
        with patch.object(guard, 'require_lab', return_value=42), \
             patch.object(guard, 'rpc_owners', side_effect=[[42], [43], [42, 43], []]):
            guard.guard_rpc(client, 'lab')
            client.socket.sendto(b'first', ('127.0.0.1', 45987))
            for _ in range(3):
                with self.assertRaises(RuntimeError):
                    client.socket.sendto(b'retry', ('127.0.0.1', 45987))
        original.sendto.assert_called_once_with(b'first', ('127.0.0.1', 45987))

    def test_second_emulator(self):
        with patch.object(guard, 'sessions', return_value={42: 'azahar.exe', 43: 'azahar.exe'}):
            with self.assertRaises(RuntimeError):
                guard.require_lab('lab')


if __name__ == '__main__':
    unittest.main()
