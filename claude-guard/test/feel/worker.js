process.parentPort.on('message', (m) => process.parentPort.postMessage('heard ' + m.data));
