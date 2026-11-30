import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App.jsx'

function createJsonResponse(data, ok = true) {
  return {
    ok,
    json: vi.fn().mockResolvedValue(data),
  }
}

function createDeferred() {
  let resolve
  let reject
  const promise = new Promise((res, rej) => {
    resolve = res
    reject = rej
  })
  return { promise, resolve, reject }
}

const sampleResults = [
  {
    id: 1,
    patientId: 'P100',
    patientName: 'Jane Doe',
    unit: 'ICU',
    orderId: 'ORD1',
    orderName: 'Complete Blood Count',
    testCode: 'WBC',
    testName: 'White Blood Cell',
    value: '14.5',
    units: '10*3/uL',
    referenceRange: '4.5-11.0',
    abnormalFlag: 'H',
    severity: 'Abnormal',
    receivedAt: '2026-11-29T12:34:56',
  },
  {
    id: 2,
    patientId: 'P200',
    patientName: 'Bob Smith',
    unit: 'ER',
    orderId: 'ORD2',
    orderName: 'Basic Metabolic Panel',
    testCode: 'K',
    testName: '',
    value: '6.8',
    units: 'mmol/L',
    referenceRange: '3.5-5.0',
    abnormalFlag: 'HH',
    severity: 'Critical',
    receivedAt: '2026-11-29T13:00:00',
  },
]

describe('App', () => {
  let fetchMock

  beforeEach(() => {
    fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('shows loading state initially and renders fetched results', async () => {
    const deferred = createDeferred()
    fetchMock.mockReturnValueOnce(deferred.promise)

    render(<App />)

    expect(screen.getByText('Loading results…')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/results?patient=&unit=',
      expect.objectContaining({ signal: expect.any(AbortSignal) }),
    )

    deferred.resolve(createJsonResponse(sampleResults))

    expect(await screen.findByText(/Jane Doe/)).toBeInTheDocument()
    expect(screen.getByText(/P100/)).toBeInTheDocument()
    expect(screen.getByText(/White Blood Cell/)).toBeInTheDocument()
    expect(screen.getByText('2026-11-29 12:34:56')).toBeInTheDocument()
    expect(screen.getByRole('cell', { name: /K.*6\.8 mmol\/L/ })).toBeInTheDocument()
    expect(screen.getByText('Critical')).toBeInTheDocument()
    expect(screen.queryByText('Loading results…')).not.toBeInTheDocument()
  })

  it('renders empty state when no flagged results exist', async () => {
    fetchMock.mockResolvedValueOnce(createJsonResponse([]))

    render(<App />)

    expect(await screen.findByText('No flagged results found.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows an error alert when initial load fails', async () => {
    fetchMock.mockResolvedValueOnce(createJsonResponse(null, false))

    render(<App />)

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Unable to load results.')
    expect(screen.queryByText('No flagged results found.')).not.toBeInTheDocument()
  })

  it('queries /api/results with patient and unit filters', async () => {
    const user = userEvent.setup()
    fetchMock.mockResolvedValue(createJsonResponse(sampleResults))

    render(<App />)
    await screen.findByText(/Jane Doe/)

    const patientInput = screen.getByLabelText('Patient name or ID')
    const unitInput = screen.getByLabelText('Patient unit')

    await user.type(patientInput, 'Jane')
    await user.type(unitInput, 'ICU')

    await waitFor(() => {
      expect(fetchMock).toHaveBeenLastCalledWith(
        '/api/results?patient=Jane&unit=ICU',
        expect.objectContaining({ signal: expect.any(AbortSignal) }),
      )
    })
  })

  it('acknowledges a result, disables controls while pending, and refreshes results', async () => {
    const user = userEvent.setup()
    const ackDeferred = createDeferred()

    fetchMock
      .mockResolvedValueOnce(createJsonResponse(sampleResults))
      .mockReturnValueOnce(ackDeferred.promise)
      .mockResolvedValueOnce(createJsonResponse([sampleResults[1]]))

    render(<App />)
    await screen.findByText(/Jane Doe/)

    const ackButtons = screen.getAllByRole('button', { name: 'Acknowledge' })
    await user.click(ackButtons[0])

    expect(fetchMock).toHaveBeenCalledWith('/api/results/1/acknowledge', { method: 'POST' })
    expect(screen.getByLabelText('Patient name or ID')).toBeDisabled()
    expect(screen.getByLabelText('Patient unit')).toBeDisabled()
    for (const button of screen.getAllByRole('button', { name: 'Acknowledge' })) {
      expect(button).toBeDisabled()
    }

    ackDeferred.resolve({ ok: true })

    await waitFor(() => {
      expect(screen.queryByText(/Jane Doe/)).not.toBeInTheDocument()
    })
    expect(screen.getByText(/Bob Smith/)).toBeInTheDocument()
    expect(screen.getByLabelText('Patient name or ID')).toBeEnabled()
  })

  it('shows an error when acknowledge request fails', async () => {
    const user = userEvent.setup()
    fetchMock
      .mockResolvedValueOnce(createJsonResponse(sampleResults))
      .mockResolvedValueOnce({ ok: false })

    render(<App />)
    await screen.findByText(/Jane Doe/)

    await user.click(screen.getAllByRole('button', { name: 'Acknowledge' })[0])

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Unable to acknowledge result. Please try again.')
    expect(screen.getByText(/Jane Doe/)).toBeInTheDocument()
    expect(screen.getByLabelText('Patient name or ID')).toBeEnabled()
  })

  it('removes the result and warns when acknowledge succeeds but refresh fails', async () => {
    const user = userEvent.setup()
    fetchMock
      .mockResolvedValueOnce(createJsonResponse(sampleResults))
      .mockResolvedValueOnce({ ok: true })
      .mockResolvedValueOnce(createJsonResponse(null, false))

    render(<App />)
    await screen.findByText(/Jane Doe/)

    await user.click(screen.getAllByRole('button', { name: 'Acknowledge' })[0])

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Result acknowledged, but refresh failed. Reload the page.')
    expect(screen.queryByText(/Jane Doe/)).not.toBeInTheDocument()
    expect(screen.getByText(/Bob Smith/)).toBeInTheDocument()
  })
})
