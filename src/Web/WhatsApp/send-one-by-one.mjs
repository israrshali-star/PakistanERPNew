import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import makeWASocket, {
    Browsers,
    DisconnectReason,
    fetchLatestBaileysVersion,
    useMultiFileAuthState
} from '@whiskeysockets/baileys'
import Pino from 'pino'

const dir = path.dirname(fileURLToPath(import.meta.url))
const jobPath = path.join(dir, 'send-job.json')
const statusPath = path.join(dir, 'send-status.json')
const sentPath = path.join(process.env.LOCALAPPDATA, 'PakistanAccountingERP', 'whatsapp-sent-company3.json')
const job = JSON.parse(readFileSync(jobPath, 'utf8'))
const message = String(job.message || '').trim()
const numbers = [...new Set((job.numbers || []).map(value => String(value).replace(/\D/g, '')).filter(value => /^923\d{9}$/.test(value)))]
const sentNumbers = []
const failedNumbers = []
let sock
let finished = false
let started = false

function writeStatus(status) {
    writeFileSync(statusPath, JSON.stringify({ ...status, at: new Date().toISOString() }, null, 2))
}

function readSent() {
    if (!existsSync(sentPath)) {
        return {}
    }
    try {
        return JSON.parse(readFileSync(sentPath, 'utf8')) || {}
    } catch {
        return {}
    }
}

function saveSent(digits) {
    const sent = readSent()
    sent[digits] = true
    writeFileSync(sentPath, JSON.stringify(sent))
}

function sleep(ms) {
    return new Promise(resolve => setTimeout(resolve, ms))
}

async function sendAll() {
    const already = readSent()
    const pending = numbers.filter(number => !already[number])
    writeStatus({ state: 'sending', sent: 0, failed: 0, total: pending.length, sentNumbers, failedNumbers })

    for (let index = 0; index < pending.length; index++) {
        const digits = pending[index]
        writeStatus({
            state: 'sending',
            sent: sentNumbers.length,
            failed: failedNumbers.length,
            total: pending.length,
            current: digits,
            sentNumbers,
            failedNumbers
        })
        try {
            await sock.sendMessage(`${digits}@s.whatsapp.net`, { text: message })
            saveSent(digits)
            sentNumbers.push(digits)
        } catch (error) {
            failedNumbers.push(digits)
            writeStatus({
                state: 'sending',
                sent: sentNumbers.length,
                failed: failedNumbers.length,
                total: pending.length,
                current: digits,
                message: error?.message ?? String(error),
                sentNumbers,
                failedNumbers
            })
        }
        if (index < pending.length - 1) {
            await sleep(5000)
        }
    }

    finished = true
    writeStatus({
        state: failedNumbers.length && !sentNumbers.length ? 'failed' : 'done',
        sent: sentNumbers.length,
        failed: failedNumbers.length,
        total: pending.length,
        sentNumbers,
        failedNumbers,
        message: failedNumbers.length
            ? `Sent ${sentNumbers.length}. ${failedNumbers.length} could not be sent.`
            : `Sent ${sentNumbers.length} message(s), one by one.`
    })
    try {
        sock?.end(undefined)
    } catch {
        // Sending is finished even if the socket is already closed.
    }
    process.exit(failedNumbers.length && !sentNumbers.length ? 1 : 0)
}

async function connect() {
    const { state, saveCreds } = await useMultiFileAuthState(path.join(dir, 'auth'))
    const { version } = await fetchLatestBaileysVersion()
    sock = makeWASocket({
        auth: state,
        version,
        logger: Pino({ level: 'silent' }),
        browser: Browsers.windows('Chrome'),
        syncFullHistory: false,
        markOnlineOnConnect: false,
        printQRInTerminal: false
    })

    sock.ev.on('creds.update', saveCreds)
    sock.ev.on('connection.update', async (update) => {
        const { connection, lastDisconnect, qr } = update
        if (qr) {
            finished = true
            writeStatus({ state: 'failed', message: 'The WhatsApp link used by this program was disconnected. WhatsApp Web or WhatsApp Desktop being open is a separate connection. Link WhatsApp again, then send.' })
            process.exit(1)
        }
        if (connection === 'open' && !started) {
            started = true
            try {
                await sendAll()
            } catch (error) {
                finished = true
                writeStatus({ state: 'failed', message: error?.message ?? String(error), sent: sentNumbers.length, failed: failedNumbers.length, sentNumbers, failedNumbers })
                process.exit(1)
            }
        }
        if (connection === 'close' && !finished) {
            const code = lastDisconnect?.error?.output?.statusCode
            if (code === DisconnectReason.loggedOut) {
                finished = true
                writeStatus({ state: 'failed', message: 'The WhatsApp link used by this program was disconnected. WhatsApp Web or WhatsApp Desktop being open is a separate connection. Link WhatsApp again, then send.' })
                process.exit(1)
            }
            connect()
        }
    })
}

if (!message || numbers.length === 0) {
    writeStatus({ state: 'failed', message: 'No message or customers to send.' })
    process.exit(1)
}

writeStatus({ state: 'starting', sent: 0, failed: 0, total: numbers.length, sentNumbers, failedNumbers })
await connect()
