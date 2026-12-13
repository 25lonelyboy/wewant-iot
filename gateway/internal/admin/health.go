package admin

import (
	"encoding/json"
	"net/http"
	"wewant-iot/gateway/internal/supervisor"
)

const (
	statusReady    = "ok"
	statusDegraded = "degraded"
)

type healthResponse struct {
	Status     string              `json:"status"`
	Components []componentResponse `json:"components"`
}

type componentResponse struct {
	Name      string `json:"name"`
	Version   string `json:"version"`
	State     string `json:"state"`
	Restarts  uint64 `json:"restarts"`
	LastError string `json:"last_error,omitempty"`
}

// healthHandler 以组件状态 JSON 回答；任一组件处于重启退避即返回 503。
func healthHandler(source Source) http.HandlerFunc {
	return func(w http.ResponseWriter, _ *http.Request) {
		health := source.Health()
		response := healthResponse{
			Status:     statusReady,
			Components: make([]componentResponse, 0, len(health.Components)),
		}
		status := http.StatusOK
		for _, component := range health.Components {
			response.Components = append(response.Components, componentResponse{
				Name:      component.Name,
				Version:   component.Version,
				State:     string(component.State),
				Restarts:  component.Restarts,
				LastError: component.LastError,
			})
			if component.State != supervisor.StateRunning {
				response.Status = statusDegraded
				status = http.StatusServiceUnavailable
			}
		}

		body, err := json.Marshal(response)
		if err != nil {
			http.Error(w, "健康快照编码失败", http.StatusInternalServerError)
			return
		}
		w.Header().Set("Content-Type", "application/json")
		w.WriteHeader(status)
		_, _ = w.Write(body)
	}
}
