// The cage hides network interfaces, and Node treats that as a crash. Answer with loopback instead.
const os = require('os'), real = os.networkInterfaces;
os.networkInterfaces = () => {
  try { return real.call(os); } catch {
    return { lo0: [{ address: '127.0.0.1', netmask: '255.0.0.0', family: 'IPv4', mac: '00:00:00:00:00:00', internal: true, cidr: '127.0.0.1/8' }] };
  }
};
