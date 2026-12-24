# -*- coding: utf-8 -*-
"""Offline unit tests for awg_build_all.py.

Run: python -m unittest discover -s tools -p "test_*.py" -v
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import awg_build_all as m


class X25519Tests(unittest.TestCase):
    # RFC 7748 section 6.1 test vectors
    ALICE_PRIV = bytes.fromhex("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a")
    ALICE_PUB = bytes.fromhex("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a")
    BOB_PRIV = bytes.fromhex("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb")
    BOB_PUB = bytes.fromhex("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f")
    SHARED = bytes.fromhex("4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742")

    def test_public_key_derivation(self):
        base = bytes([9]) + bytes(31)
        self.assertEqual(m.x25519(self.ALICE_PRIV, base), self.ALICE_PUB)
        self.assertEqual(m.x25519(self.BOB_PRIV, base), self.BOB_PUB)

    def test_shared_secret(self):
        self.assertEqual(m.x25519(self.ALICE_PRIV, self.BOB_PUB), self.SHARED)
        self.assertEqual(m.x25519(self.BOB_PRIV, self.ALICE_PUB), self.SHARED)


class MakeConfTests(unittest.TestCase):
    def test_conf_format(self):
        priv = bytes(range(32))
        data = {
            "peer_ip": "10.88.0.78",
            "server_key": "SERVERKEYBASE64=",
            "server_ip": "91.90.120.131",
            "server_port": 1338,
            "dns_servers": ["10.0.0.243", "10.0.0.242"],
            "obfuscation": {"jc": 5, "jmin": 25, "jmax": 100, "s1": 5, "s2": 3,
                            "h1": 1234567891, "h2": 1234567892,
                            "h3": 1234567893, "h4": 1234567894},
        }
        conf = m.make_conf(priv, data)
        self.assertIn("\r\n", conf)
        self.assertIn("PrivateKey = " + m.b64(priv), conf)
        self.assertIn("Address = 10.88.0.78/32", conf)
        self.assertIn("DNS = 10.0.0.243, 10.0.0.242", conf)
        self.assertIn("Endpoint = 91.90.120.131:1338", conf)
        self.assertIn("Jc = 5", conf)
        self.assertIn("H1 = 1234567891", conf)
        self.assertIn("PublicKey = SERVERKEYBASE64=", conf)
        self.assertIn("AllowedIPs = 0.0.0.0/0", conf)
        self.assertIn("PersistentKeepalive = 25", conf)


if __name__ == "__main__":
    unittest.main()
