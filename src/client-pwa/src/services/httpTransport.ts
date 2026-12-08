import type { ProblemDetails } from '../types/api';

export class ApiError extends Error {
  public readonly status: number;
  public readonly problem: ProblemDetails;
  public readonly isNetworkError: boolean;

  public constructor(
    message: string,
    status: number,
    problem: ProblemDetails = {},
    isNetworkError = false,
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
    this.isNetworkError = isNetworkError;
  }
}

export type JsonRequester = <TResponse>(
  path: string,
  init?: RequestInit,
) => Promise<TResponse>;

export async function parseProblemDetails(response: Response): Promise<ProblemDetails> {
  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.includes('json')) {
    const text = await response.text().catch(() => '');
    return {
      status: response.status,
      title: response.statusText || 'Błąd żądania',
      detail: text || undefined,
    };
  }

  try {
    const parsed = (await response.json()) as ProblemDetails;
    return {
      ...parsed,
      status: parsed.status ?? response.status,
    };
  } catch {
    return {
      status: response.status,
      title: response.statusText || 'Błąd odpowiedzi serwera',
    };
  }
}

export function formatProblemMessage(problem: ProblemDetails, fallbackStatus: number): string {
  if (problem.detail) {
    return problem.detail;
  }
  if (problem.errors) {
    const firstKey = Object.keys(problem.errors)[0];
    const firstMsg = firstKey ? problem.errors[firstKey]?.[0] : undefined;
    if (firstMsg) {
      return firstMsg;
    }
  }
  if (problem.title) {
    return problem.title;
  }
  return `Żądanie nie powiodło się (HTTP ${fallbackStatus}).`;
}

function buildJsonHeaders(init: RequestInit): Headers {
  const headers = new Headers(init.headers);
  headers.set('Accept', 'application/json, application/problem+json');
  if (init.body !== undefined && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  return headers;
}

export function createJsonRequester(
  baseUrl = '',
  fetchImpl: typeof fetch = fetch,
): JsonRequester {
  return async function requestJson<TResponse>(
    path: string,
    init: RequestInit = {},
  ): Promise<TResponse> {
    const headers = buildJsonHeaders(init);

    let response: Response;
    try {
      response = await fetchImpl(`${baseUrl}${path}`, { ...init, headers });
    } catch (error) {
      const reason = error instanceof Error ? error.message : 'Brak połączenia z serwerem';
      throw new ApiError(reason, 0, { title: 'Brak połączenia', detail: reason }, true);
    }

    if (!response.ok) {
      const problem = await parseProblemDetails(response);
      throw new ApiError(
        formatProblemMessage(problem, response.status),
        response.status,
        problem,
        false,
      );
    }

    if (response.status === 204) {
      return undefined as TResponse;
    }

    return (await response.json()) as TResponse;
  };
}
