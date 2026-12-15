"""Build MSIX with Microsoft MSIX SDK and sign with osslsigncode.

Set MAKEMSIX and OSSLSIGNCODE to the respective executable paths.
Private development keys are temporary and never included in delivery archives.
"""
from pathlib import Path
import os, subprocess, tempfile, datetime as dt
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import NameOID, ExtendedKeyUsageOID


def package(layout, output):
    layout, output = Path(layout).resolve(), Path(output).resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    makemsix = os.environ.get('MAKEMSIX', 'makemsix')
    signer = os.environ.get('OSSLSIGNCODE', 'osslsigncode')
    cert_path = output.with_suffix('.cer')
    for name in ('AppxSignature.p7x', 'AppxBlockMap.xml', '[Content_Types].xml'):
        if (layout / name).exists():
            raise ValueError('Use a clean payload directory, without ' + name)
    with tempfile.TemporaryDirectory(prefix='sm-msix-') as tmp:
        tmp = Path(tmp)
        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        subject = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, 'DarcReis UWP Lab')])
        now = dt.datetime.now(dt.timezone.utc)
        cert = (x509.CertificateBuilder().subject_name(subject).issuer_name(subject)
                .public_key(key.public_key()).serial_number(x509.random_serial_number())
                .not_valid_before(now-dt.timedelta(days=1)).not_valid_after(now+dt.timedelta(days=365))
                .add_extension(x509.BasicConstraints(ca=False, path_length=None), True)
                .add_extension(x509.KeyUsage(True,False,False,False,False,False,False,False,False), True)
                .add_extension(x509.ExtendedKeyUsage([ExtendedKeyUsageOID.CODE_SIGNING]), False)
                .sign(key, hashes.SHA256()))
        (tmp/'key.pem').write_bytes(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
        (tmp/'cert.pem').write_bytes(cert.public_bytes(serialization.Encoding.PEM))
        subprocess.run([makemsix,'pack','-d',str(layout),'-p',str(tmp/'unsigned.msix')],check=True)
        subprocess.run([signer,'sign','-certs',str(tmp/'cert.pem'),'-key',str(tmp/'key.pem'),'-in',str(tmp/'unsigned.msix'),'-out',str(output)],check=True)
        subprocess.run([signer,'verify','-CAfile',str(tmp/'cert.pem'),'-in',str(output)],check=True)
        subprocess.run([makemsix,'unpack','-p',str(output),'-d',str(tmp/'validated'),'-ac'],check=True)
        cert_path.write_bytes(cert.public_bytes(serialization.Encoding.DER))
    return output


if __name__ == '__main__':
    import sys
    if len(sys.argv) != 3:
        raise SystemExit('package_layout.py clean-payload-directory output-Com-ROM.msix')
    package(sys.argv[1], sys.argv[2])
