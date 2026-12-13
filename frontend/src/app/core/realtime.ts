import { signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, HttpTransportType, LogLevel } from '@microsoft/signalr';
import { Api } from './api';

const events = ['ParticipantJoined', 'ParticipantDisconnected', 'ParticipantReconnected', 'ConsentUpdated', 'ChallengeStarted',
  'QuestionPresented', 'AnswerSubmitted', 'ProgressUpdated', 'QuestionTimedOut', 'ChallengeSubmitted', 'AnalysisStarted',
  'AnalysisCompleted', 'ResultRevealed', 'ResultAccessExpired', 'ResultAccessRevoked', 'ChallengeCancelled', 'SessionStateChanged'];

export class Realtime {
  readonly online = signal(false);
  private connection?: HubConnection;
  private disposed = false;
  private retry?: ReturnType<typeof setTimeout>;
  private heartbeat?: ReturnType<typeof setInterval>;
  private readonly seen = new Set<string>();

  constructor(private readonly api: Api, private readonly role: 'admin' | 'participant',
    private readonly changed: (event: string) => void, private readonly watch?: string) {}

  async start() {
    try {
      const { hubUrl } = await this.api.config();
      if (this.disposed) return;
      const connection = new HubConnectionBuilder()
        .withUrl(hubUrl, {
          transport: HttpTransportType.WebSockets, skipNegotiation: true, withCredentials: false,
          accessTokenFactory: async () => (this.role === 'admin' ? await this.api.adminToken() : this.api.participantToken()) ?? '',
        })
        .withAutomaticReconnect([0, 1000, 2500, 6000, 12000])
        .configureLogging(LogLevel.None).build();
      this.connection = connection;
      events.forEach(name => connection.on(name, (event: { eventId: string }) => {
        if (!this.seen.has(event.eventId)) {
          if (this.seen.size > 128) this.seen.clear();
          this.seen.add(event.eventId);
          this.changed(name);
        }
      }));
      connection.onreconnecting(() => this.online.set(false));
      connection.onreconnected(() => { void this.connected().catch(() => this.online.set(false)); });
      connection.onclose(() => { this.online.set(false); this.schedule(); });
      await this.connect();
      this.heartbeat = setInterval(() => {
        if (this.role === 'participant' && connection.state === HubConnectionState.Connected)
          void connection.invoke('Heartbeat').catch(() => this.online.set(false));
      }, 16000);
    } catch { this.schedule(); }
  }

  private async connect() {
    if (this.disposed || this.connection?.state !== HubConnectionState.Disconnected) return;
    try { await this.connection.start(); await this.connected(); }
    catch { this.schedule(); }
  }

  private async connected() {
    if (!this.connection || this.disposed) return;
    if (this.watch === 'dashboard') await this.connection.invoke('WatchDashboard');
    else if (this.watch) await this.connection.invoke('Watch', this.watch);
    this.online.set(true);
    this.changed('Reconnected');
  }

  private schedule() {
    if (this.disposed) return;
    clearTimeout(this.retry);
    this.retry = setTimeout(() => { void (this.connection ? this.connect() : this.start()); }, 5000);
  }

  stop() {
    this.disposed = true;
    clearTimeout(this.retry);
    clearInterval(this.heartbeat);
    void this.connection?.stop().catch(() => undefined);
  }
}
