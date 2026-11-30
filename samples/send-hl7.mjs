import fs from 'node:fs'
import net from 'node:net'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const VT = 0x0b
const FS = 0x1c
const CR = 0x0d

function parseArgs(argv) {
  const options = {
    host: process.env.MLLP_HOST || '127.0.0.1',
    port: Number(process.env.MLLP_PORT || 2575),
    files: [],
  }

  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--host' && i + 1 < argv.length) {
      options.host = argv[++i]
    } else if (arg === '--port' && i + 1 < argv.length) {
      options.port = Number(argv[++i])
    } else if (arg === '--help' || arg === '-h') {
      console.log('Usage: node samples/send-hl7.mjs [--host 127.0.0.1] [--port 2575] [file.hl7 ...]')
      process.exit(0)
    } else {
      options.files.push(arg)
    }
  }

  return options
}

function normalizeHl7(rawText) {
  const lines = rawText
    .replace(/\r\n/g, '\n')
    .split(/[\r\n]/)
    .filter(line => line.length > 0)
  return `${lines.join('\r')}\r`
}

function summarizeMessage(hl7) {
  const segments = hl7.split('\r').filter(Boolean)
  const msh = segments.find(s => s.startsWith('MSH'))?.split('|') ?? []
  const pid = segments.find(s => s.startsWith('PID'))?.split('|') ?? []
  const obxs = segments.filter(s => s.startsWith('OBX')).map(s => {
    const f = s.split('|')
    return `${f[3] || '?'} = ${f[5] || ''} ${f[6] || ''} (range: ${f[7] || '-'}, flag: ${f[8] || 'none'})`
  })
  return {
    controlId: msh[9] || '(unknown)',
    patient: `${pid[3]?.split('^')[0] || '?'} (${pid[5] || '?'})`,
    obxs,
  }
}

function frameMllp(hl7) {
  const payload = Buffer.from(hl7, 'utf8')
  return Buffer.concat([Buffer.from([VT]), payload, Buffer.from([FS, CR])])
}

function sendFrame(socket, frame) {
  return new Promise((resolve, reject) => {
    const chunks = []

    function cleanup() {
      socket.off('data', onData)
      socket.off('error', onError)
      socket.off('close', onClose)
    }

    function onError(err) {
      cleanup()
      reject(err)
    }

    function onClose() {
      cleanup()
      reject(new Error('Connection closed by server before an MLLP ACK was received.'))
    }

    function onData(chunk) {
      chunks.push(chunk)
      const combined = Buffer.concat(chunks)
      const start = combined.indexOf(VT)
      const end = combined.indexOf(Buffer.from([FS, CR]))
      if (start !== -1 && end > start) {
        cleanup()
        resolve(combined.subarray(start + 1, end).toString('utf8'))
      }
    }

    socket.on('data', onData)
    socket.on('error', onError)
    socket.on('close', onClose)
    socket.write(frame)
  })
}

async function main() {
  const { host, port, files } = parseArgs(process.argv.slice(2))
  const scriptDir = path.dirname(fileURLToPath(import.meta.url))

  const targetFiles = files.length > 0
    ? files.map(f => path.resolve(f))
    : fs.readdirSync(scriptDir)
        .filter(name => name.endsWith('.hl7'))
        .sort()
        .map(name => path.join(scriptDir, name))

  if (targetFiles.length === 0) {
    console.error('No .hl7 files found to send.')
    process.exit(1)
  }

  const socket = net.createConnection({ host, port })
  socket.setTimeout(5000)
  await new Promise((resolve, reject) => {
    socket.once('connect', resolve)
    socket.once('error', reject)
    socket.once('timeout', () => reject(new Error(`Timed out connecting to ${host}:${port}`)))
  })

  try {
    console.log(`Connected to MLLP listener at ${host}:${port}\n`)
    for (const filePath of targetFiles) {
      const hl7 = normalizeHl7(fs.readFileSync(filePath, 'utf8'))
      const summary = summarizeMessage(hl7)
      console.log(`=== ${path.basename(filePath)} (MSH-10: ${summary.controlId}, Patient: ${summary.patient}) ===`)
      for (const obx of summary.obxs) {
        console.log(`  OBX: ${obx}`)
      }

      const ack = await sendFrame(socket, frameMllp(hl7))
      const msa = ack.split('\r').find(s => s.startsWith('MSA')) ?? '(no MSA segment)'
      console.log(`  ACK: ${msa}`)
      console.log('')
    }
  } finally {
    socket.end()
  }
}

main().catch(err => {
  console.error(`Failed to send HL7 messages: ${err.message}`)
  process.exit(1)
})
